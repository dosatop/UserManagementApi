using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UserManagementApi.DTOs.Auth.Roles;
using UserManagementApi.Models.EmailModels;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Controllers;

// Admins only: this sends any content to any address.
[Authorize(Roles = Roles.Admin + "," + Roles.SuperAdmin)]
[ApiController]
[Route("api/[controller]")]
public class EmailController(
    IEmailService emailService
   ) : ControllerBase
{
    private readonly IEmailService _emailService = emailService;

    [HttpPost("send")]
    public async Task<IActionResult> SendEmail([FromBody] EmailRequest request, CancellationToken ct)
    {
        var error = await _emailService.SendAsync(
            request.To,
            request.Subject,
            request.HtmlContent,
            ct);

        return error == null
            ? Ok(new { message = "Email successfully sent" })
            : StatusCode(503, new { message = error });
    }
}