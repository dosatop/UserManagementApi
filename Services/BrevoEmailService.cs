using System.Net;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Services;

// ====================================================================
// BREVO EMAIL SERVICE
// ====================================================================
// Sends over HTTPS, so it works on hosts that block SMTP ports.
//
// Settings (environment variables on Render, or dotnet user-secrets locally):
//   EMAIL_PROVIDER    brevo                 (turns this service on)
//   BREVO_API_KEY     xkeysib-xxxxxxxx      (an API key, not an SMTP key)
//   BREVO_FROM_EMAIL  you@example.com       (a sender verified in Brevo)
//   BREVO_FROM_NAME   Smart School          (optional)
//
// Registered in Program.cs.

public class BrevoEmailService(HttpClient http, IConfiguration configuration, ILogger<BrevoEmailService> logger) : IEmailService
{
    private readonly HttpClient _http = http;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<BrevoEmailService> _logger = logger;

    public async Task<string?> SendAsync(string to, string subject, string html, CancellationToken ct = default)
    {
        var apiKey = _configuration["BREVO_API_KEY"]?.Trim();
        var fromEmail = _configuration["BREVO_FROM_EMAIL"]?.Trim();
        var fromName = _configuration["BREVO_FROM_NAME"];
        if (string.IsNullOrWhiteSpace(fromName)) fromName = "Smart School";

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromEmail))
            return "Email is not set up on the server (BREVO_API_KEY / BREVO_FROM_EMAIL missing).";

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email")
        {
            Content = JsonContent.Create(new
            {
                sender = new { name = fromName, email = fromEmail },
                to = new[] { new { email = to } },
                subject,
                htmlContent = html,
            }),
        };

        try
        {
            request.Headers.Add("api-key", apiKey);

            using var response = await _http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation("BREVO: accepted '{Subject}' to {To}", subject, to);
                return null;
            }

            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("BREVO: {Status} sending to {To}: {Body}", (int)response.StatusCode, to, body);

            return response.StatusCode == HttpStatusCode.Unauthorized
                ? "The email service rejected the request. Check the Brevo API key and its authorized IPs."
                : "The email could not be sent.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "BREVO: failed sending to {To}", to);
            return "The email could not be sent.";
        }
    }
}
