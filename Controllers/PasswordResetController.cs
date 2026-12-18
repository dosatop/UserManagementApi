using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UserManagementApi.DTOs.Auth.Roles;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Controllers;

// ====================================================================
// PASSWORD RESET (school admin / super admin)
// ====================================================================
//   POST api/password-reset/users/{id}
//     id   = user id, or a student / teacher / parent profile id
//     body = { "newPassword": null, "sendEmail": true }
//            newPassword empty → a temporary one is generated
//   200 → { userId, fullName, email, temporaryPassword, emailSent, emailError }

[ApiController]
[Route("api/password-reset")]
[Authorize(Roles = Roles.Admin + "," + Roles.SuperAdmin)]
public class PasswordResetController(IPasswordResetService service) : ControllerBase
{
    private readonly IPasswordResetService _service = service;

    [HttpPost("users/{id}")]
    public async Task<IActionResult> Reset(string id, [FromBody] ResetPasswordRequest? request)
    {
        var callerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (callerId == null) return Unauthorized();

        var result = await _service.ResetAsync(callerId, id, request ?? new ResetPasswordRequest(null));

        return result.Success
            ? Ok(result.Data)
            : StatusCode(result.Status, new { message = result.Error });
    }
}
