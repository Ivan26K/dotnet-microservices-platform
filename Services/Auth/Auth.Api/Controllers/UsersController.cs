using System.Security.Claims;
using Auth.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers;

public record RoleRequest(string Role);

[ApiController]
[Route("users")]
[Authorize]
public class UsersController(UserManager<ApplicationUser> users) : ControllerBase
{
    /// <summary>Поточний користувач (будь-яка роль).</summary>
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = await users.FindByIdAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return user is null ? NotFound() : Ok(new { user.Id, user.Email, user.FullName, user.EmailConfirmed, roles = await users.GetRolesAsync(user) });
    }

    [HttpGet]
    [Authorize(Policy = "Admin")]
    public async Task<IActionResult> GetAll()
        => Ok(await users.Users.OrderBy(u => u.Email).Select(u => new { u.Id, u.Email, u.FullName, u.EmailConfirmed, u.LockoutEnd }).ToListAsync());

    [HttpPost("{id}/roles")]
    [Authorize(Policy = "Admin")]
    public async Task<IActionResult> AddRole(string id, RoleRequest req)
    {
        if (req.Role is not (Roles.User or Roles.Admin)) return ValidationProblem(detail: "Unknown role");
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        var r = await users.AddToRoleAsync(user, req.Role);
        return r.Succeeded ? NoContent() : Conflict(r.Errors);
    }

    [HttpDelete("{id}/roles/{role}")]
    [Authorize(Policy = "Admin")]
    public async Task<IActionResult> RemoveRole(string id, string role)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        await users.RemoveFromRoleAsync(user, role);
        return NoContent();
    }
}
