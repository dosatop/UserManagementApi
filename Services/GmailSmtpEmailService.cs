using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Services;

// ====================================================================
// GMAIL SMTP EMAIL SERVICE
// ====================================================================
// Sends from your Gmail account to anyone (about 500 emails a day).
//
// NuGet:  dotnet add package MailKit
//
// Environment variables (Render → Environment):
//   SMTP_USER        yourname@gmail.com
//   SMTP_PASSWORD    16-character Google App Password (not your normal
//                    Gmail password; spaces are removed automatically)
//   SMTP_FROM_NAME   Smart School                (optional)
//   SMTP_HOST        smtp.gmail.com              (optional)
//   SMTP_PORT        587                         (optional; 465 also works)
//
// Register in Program.cs (instead of the Resend line):
//   builder.Services.AddScoped<IEmailService, GmailSmtpEmailService>();

public class GmailSmtpEmailService(ILogger<GmailSmtpEmailService> logger) : IEmailService
{
    private readonly ILogger<GmailSmtpEmailService> _logger = logger;

    public async Task<string?> SendAsync(string to, string subject, string html, CancellationToken ct = default)
    {
        var user = Environment.GetEnvironmentVariable("SMTP_USER")?.Trim();
        var password = Environment.GetEnvironmentVariable("SMTP_PASSWORD")?.Replace(" ", "");
        var fromName = Environment.GetEnvironmentVariable("SMTP_FROM_NAME") ?? "Smart School";
        var host = Environment.GetEnvironmentVariable("SMTP_HOST") ?? "smtp.gmail.com";
        var port = int.TryParse(Environment.GetEnvironmentVariable("SMTP_PORT"), out var p) ? p : 587;

        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
            return "Email is not set up on the server (SMTP_USER / SMTP_PASSWORD missing).";

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName, user));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder
        {
            HtmlBody = html,
            TextBody = "Your password has been reset. Open this email in an app that shows HTML to see your new password.",
        }.ToMessageBody();

        using var client = new SmtpClient { Timeout = 15_000 };

        try
        {
            var security = port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;

            await client.ConnectAsync(host, port, security, ct);
            await client.AuthenticateAsync(user, password, ct);
            await client.SendAsync(FormatOptions.Default, message, ct);
            await client.DisconnectAsync(true, ct);

            _logger.LogInformation("SMTP: sent '{Subject}' to {To}", subject, to);
            return null;
        }
        catch (AuthenticationException ex)
        {
            _logger.LogWarning(ex, "SMTP: login rejected for {User}", user);
            return "The email server rejected the login. Check the Gmail App Password.";
        }
        catch (Exception ex) when (ex is SocketException or TimeoutException or OperationCanceledException)
        {
            _logger.LogWarning(ex, "SMTP: could not reach {Host}:{Port}", host, port);
            return "Could not reach the email server.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SMTP: failed sending to {To}", to);
            return "The email could not be sent.";
        }
    }
}
