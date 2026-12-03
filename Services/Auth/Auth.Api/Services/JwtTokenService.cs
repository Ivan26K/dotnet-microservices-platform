using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Auth.Api.Data;
using Microsoft.Extensions.Hosting.Security;
using Microsoft.IdentityModel.Tokens;

namespace Auth.Api.Services;

public interface IJwtTokenService
{
    string GenerateAccessToken(ApplicationUser user, IEnumerable<string> roles);
    (string Token, string Hash, DateTime ExpiresAt) GenerateRefreshToken();
    ClaimsPrincipal? ValidateToken(string token);
    static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed class JwtTokenService(Microsoft.Extensions.Options.IOptions<JwtSettings> options) : IJwtTokenService
{
    private readonly JwtSettings _s = options.Value;

    /// <summary>Access token на 15 хв: sub, unique_name, email, jti і ролі.</summary>
    public string GenerateAccessToken(ApplicationUser user, IEnumerable<string> roles)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.UniqueName, user.UserName!),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

        var token = new JwtSecurityToken(_s.Issuer, _s.Audience, claims,
            expires: DateTime.UtcNow.AddMinutes(_s.AccessTokenMinutes),
            signingCredentials: new SigningCredentials(JwtSettings.Key(_s), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>Криптографічно випадковий refresh token на 7 днів; у БД — лише хеш.</summary>
    public (string Token, string Hash, DateTime ExpiresAt) GenerateRefreshToken()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        return (token, IJwtTokenService.Hash(token), DateTime.UtcNow.AddDays(_s.RefreshTokenDays));
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        try { return new JwtSecurityTokenHandler().ValidateToken(token, JwtSettings.Parameters(_s), out _); }
        catch (SecurityTokenException) { return null; }
    }
}

/// <summary>Dev-«пошта»: одноразові токени підтвердження email і скидання пароля пишуться в лог (без SMTP).</summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> logger)
{
    public void Send(string to, string subject, string link) => logger.LogInformation("EMAIL to {To}: {Subject} → {Link}", to, subject, link);
}
