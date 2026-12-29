using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Controllers;

// ====================================================================
// EMAIL VERIFICATION (any signed-in user, for their own email)
// ====================================================================
//   POST api/account/email/send-code   (no body)
//   POST api/account/email/verify      { "code": "123456" }
//   Both return { message }.
//
// Login and api/user/profile return "emailVerified", so the app knows
// when to show the verification screen.

[ApiController]
[Route("api/account/email")]
[Authorize]
public class EmailVerificationController(IEmailVerificationService service) : ControllerBase
{
    private readonly IEmailVerificationService _service = service;

    public record VerifyEmailRequest(string? Code);

    [HttpPost("send-code")]
    public async Task<IActionResult> SendCode(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Unauthorized();

        return ToResponse(await _service.SendCodeAsync(userId, ct));
    }

    [HttpPost("verify")]
    public async Task<IActionResult> Verify([FromBody] VerifyEmailRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Unauthorized();

        return ToResponse(await _service.VerifyAsync(userId, request.Code));
    }

    private ObjectResult ToResponse(EmailVerificationResult result) =>
        StatusCode(result.Status, new { message = result.Message });
}
