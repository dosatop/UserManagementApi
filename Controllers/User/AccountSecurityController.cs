using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using UserManagementApi.Models; // ← User

namespace UserManagementApi.Controllers;

// ====================================================================
// ACCOUNT SECURITY — any signed-in user
// ====================================================================
//   POST api/account/verify-password   { "password": "..." }
//     200 { valid: true }  → correct
//     400 { valid: false, message } → wrong
//
// Used by the app before turning on fingerprint / Face ID login, so a
// mistyped password is caught now instead of at the next login.
// Checks the password only: no new token, no session change.

[ApiController]
[Route("api/account")]
[Authorize]
public class AccountSecurityController(UserManager<User> userManager) : ControllerBase
{
    private readonly UserManager<User> _userManager = userManager;

    public record VerifyPasswordRequest(string Password);

    [HttpPost("verify-password")]
    public async Task<IActionResult> VerifyPassword([FromBody] VerifyPasswordRequest request)
    {
        if (string.IsNullOrEmpty(request.Password))
            return BadRequest(new { valid = false, message = "Password is required." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = userId == null ? null : await _userManager.FindByIdAsync(userId);
        if (user == null) return Unauthorized();

        // Respect lockout so this can't be used to guess passwords.
        if (await _userManager.IsLockedOutAsync(user))
            return BadRequest(new
            {
                valid = false,
                message = "Too many wrong attempts. Try again later.",
            });

        var ok = await _userManager.CheckPasswordAsync(user, request.Password);

        if (!ok)
        {
            await _userManager.AccessFailedAsync(user);
            return BadRequest(new { valid = false, message = "Incorrect password." });
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return Ok(new { valid = true });
    }
}
