using System.Net.Http.Headers;
using System.Net.Http.Json;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Services;

// ====================================================================
// RESEND EMAIL SERVICE
// ====================================================================
// Environment variables (Render → Environment):
//   RESEND_API_KEY   re_xxxxxxxx           (from resend.com → API Keys)
//   RESEND_FROM      Smart School <no-reply@yourdomain.com>
//
// Until you verify a domain in Resend, the only sender allowed is
// "onboarding@resend.dev", and it can only email YOUR OWN Resend
// account address. Verify a domain to email real users.
//
// Register in Program.cs:
//   builder.Services.AddHttpClient<IEmailService, ResendEmailService>();

public class ResendEmailService(HttpClient http, ILogger<ResendEmailService> logger) : IEmailService
{
    private readonly HttpClient _http = http;
    private readonly ILogger<ResendEmailService> _logger = logger;

    public async Task<string?> SendAsync(string to, string subject, string html, CancellationToken ct = default)
    {
        var apiKey = Environment.GetEnvironmentVariable("RESEND_API_KEY");
        var from = Environment.GetEnvironmentVariable("RESEND_FROM")
                   ?? "Smart School <onboarding@resend.dev>";

        if (string.IsNullOrWhiteSpace(apiKey))
            return "Email is not set up on the server (RESEND_API_KEY is missing).";

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
        {
            Content = JsonContent.Create(new { from, to = new[] { to }, subject, html }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        try
        {
            using var response = await _http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return null;

            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("RESEND: {Status} sending to {To}: {Body}", (int)response.StatusCode, to, body);
            return "The email could not be sent.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "RESEND: failed sending to {To}", to);
            return "The email could not be sent.";
        }
    }
}
