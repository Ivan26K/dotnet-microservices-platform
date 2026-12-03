using System.ComponentModel.DataAnnotations;
using Auth.Api.Data;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.Security;
using Microsoft.Extensions.Options;

namespace Auth.Api.Controllers;

public record RegisterRequest([Required, EmailAddress] string Email, [Required, MinLength(8)] string Password, string? FullName);
public record LoginRequest([Required] string Email, [Required] string Password);
public record EmailRequest([Required, EmailAddress] string Email);
public record ConfirmEmailRequest([Required] string UserId, [Required] string Token);
public record ResetPasswordRequest([Required, EmailAddress] string Email, [Required] string Token, [Required, MinLength(8)] string NewPassword);
public record TokenResponse(string AccessToken, DateTime ExpiresAt, string TokenType = "Bearer");

/// <summary>
/// register / login / refresh / revoke / logout + email verification і password reset (одноразові токени Identity).
/// Access token — у тілі відповіді; refresh token — у HttpOnly cookie (rotation при кожному refresh).
/// </summary>
[ApiController]
[Route("auth")]
public class AuthController(
    UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, AuthDbContext db,
    IJwtTokenService tokens, IOptions<JwtSettings> jwt, LogEmailSender email, ILogger<AuthController> logger) : ControllerBase
{
    private const string RefreshCookie = "refresh_token";

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest req)
    {
        var user = new ApplicationUser { UserName = req.Email, Email = req.Email, FullName = req.FullName };
        var result = await users.CreateAsync(user, req.Password);
        if (!result.Succeeded) return ValidationProblem(ToModelState(result));
        await users.AddToRoleAsync(user, Roles.User);

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        email.Send(user.Email!, "Confirm your email", $"/auth/confirm-email?userId={user.Id}&token={Uri.EscapeDataString(token)}");
        logger.LogInformation("User {UserId} registered", user.Id);
        return Created($"/users/{user.Id}", new { user.Id, user.Email, emailConfirmationRequired = true });
    }

    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest req)
    {
        var user = await users.FindByIdAsync(req.UserId);
        if (user is null) return NotFound();
        var result = await users.ConfirmEmailAsync(user, req.Token);         // токен одноразовий: повторне використання → 400
        return result.Succeeded ? NoContent() : ValidationProblem(ToModelState(result));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is null) return Unauthorized(new ProblemDetails { Title = "Invalid credentials", Status = 401 });
        var check = await signIn.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);
        if (check.IsLockedOut) return Problem(statusCode: 423, title: "Account locked", detail: "Too many failed attempts");
        if (!check.Succeeded) return Unauthorized(new ProblemDetails { Title = "Invalid credentials", Status = 401 });
        if (!user.EmailConfirmed) return Problem(statusCode: 403, title: "Email not confirmed");

        logger.LogInformation("User {UserId} logged in", user.Id);
        return Ok(await IssueTokensAsync(user));
    }

    /// <summary>Rotation: старий refresh token відкликається, видається новий. Повторне використання відкликаного → відкликаються всі токени користувача.</summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        if (!Request.Cookies.TryGetValue(RefreshCookie, out var raw) || string.IsNullOrEmpty(raw)) return Unauthorized();
        var hash = IJwtTokenService.Hash(raw);
        var stored = await db.RefreshTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.TokenHash == hash);
        if (stored?.User is null) return Unauthorized();

        if (!stored.IsActive)
        {
            if (stored.RevokedAt is not null)   // reuse detection
            {
                await db.RefreshTokens.Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow).SetProperty(t => t.RevokeReason, "ReuseDetected"));
                logger.LogWarning("Refresh token reuse detected for user {UserId}; all tokens revoked", stored.UserId);
            }
            return Unauthorized();
        }

        var response = await IssueTokensAsync(stored.User, replacing: stored);
        return Ok(response);
    }

    [Authorize]
    [HttpPost("revoke")]
    public async Task<IActionResult> Revoke()
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var count = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow).SetProperty(t => t.RevokeReason, "Revoked"));
        Response.Cookies.Delete(RefreshCookie);
        return Ok(new { revoked = count });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Request.Cookies.TryGetValue(RefreshCookie, out var raw) && !string.IsNullOrEmpty(raw))
        {
            var hash = IJwtTokenService.Hash(raw);
            await db.RefreshTokens.Where(t => t.TokenHash == hash && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow).SetProperty(t => t.RevokeReason, "Logout"));
        }
        Response.Cookies.Delete(RefreshCookie);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(EmailRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is not null)
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            email.Send(user.Email!, "Reset password", $"/auth/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}");
        }
        return Accepted();   // однакова відповідь — не розкриваємо, чи існує email
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is null) return ValidationProblem();
        var result = await users.ResetPasswordAsync(user, req.Token, req.NewPassword);   // security stamp змінюється → токен одноразовий
        if (!result.Succeeded) return ValidationProblem(ToModelState(result));
        await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow).SetProperty(t => t.RevokeReason, "PasswordReset"));
        return NoContent();
    }

    private async Task<TokenResponse> IssueTokensAsync(ApplicationUser user, RefreshToken? replacing = null)
    {
        var roles = await users.GetRolesAsync(user);
        var access = tokens.GenerateAccessToken(user, roles);
        var (refresh, hash, expires) = tokens.GenerateRefreshToken();
        db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = hash, ExpiresAt = expires });
        if (replacing is not null)
        {
            replacing.RevokedAt = DateTime.UtcNow;
            replacing.ReplacedByTokenHash = hash;
            replacing.RevokeReason = "Rotated";
        }
        await db.SaveChangesAsync();

        Response.Cookies.Append(RefreshCookie, refresh, new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Strict, Expires = expires, Path = "/auth"
        });
        return new TokenResponse(access, DateTime.UtcNow.AddMinutes(jwt.Value.AccessTokenMinutes));
    }

    private static Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary ToModelState(IdentityResult r)
    {
        var ms = new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary();
        foreach (var e in r.Errors) ms.AddModelError(e.Code, e.Description);
        return ms;
    }
}

public static class Roles
{
    public const string User = "User";
    public const string Admin = "Admin";
}
