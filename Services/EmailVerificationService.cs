using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using UserManagementApi.Models;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Services;

// ====================================================================
// EMAIL VERIFICATION
// ====================================================================
// Codes come from ASP.NET Identity (see EmailConfirmationTokenProvider
// in Program.cs). They are 6 digits, last a few minutes, are tied to the
// user's current email, and are never stored in the database.

public class EmailVerificationService(
    UserManager<User> userManager,
    IEmailService email,
    IMemoryCache cache) : IEmailVerificationService
{
    private static readonly TimeSpan ResendDelay = TimeSpan.FromSeconds(60);

    private readonly UserManager<User> _userManager = userManager;
    private readonly IEmailService _email = email;
    private readonly IMemoryCache _cache = cache;

    public async Task<EmailVerificationResult> SendCodeAsync(string userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return EmailVerificationResult.Fail("Please sign in again.", 401);

        if (string.IsNullOrWhiteSpace(user.Email))
            return EmailVerificationResult.Fail("Your account has no email address.");

        if (user.EmailConfirmed)
            return EmailVerificationResult.Ok("Your email is already verified.");

        // Keyed by address too, so a corrected email can be used right away.
        var cacheKey = $"email-verification:{user.Id}:{user.Email}";
        if (_cache.TryGetValue(cacheKey, out _))
            return EmailVerificationResult.Fail("Please wait a minute before asking for another code.", 429);

        _cache.Set(cacheKey, true, ResendDelay);

        var code = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var error = await _email.SendAsync(
            user.Email,
            "Your verification code",
            EmailHtml(user.FullName, code),
            ct);

        if (error != null)
        {
            _cache.Remove(cacheKey); // nothing was sent, so allow a retry
            return EmailVerificationResult.Fail(error, 503);
        }

        return EmailVerificationResult.Ok("Verification code sent. Check your email.");
    }

    public async Task<EmailVerificationResult> VerifyAsync(string userId, string? code)
    {
        code = code?.Trim();
        if (string.IsNullOrEmpty(code))
            return EmailVerificationResult.Fail("Enter the code from your email.");

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return EmailVerificationResult.Fail("Please sign in again.", 401);

        if (user.EmailConfirmed)
            return EmailVerificationResult.Ok("Your email is already verified.");

        // Lockout stops anyone from guessing all the 6-digit codes.
        if (await _userManager.IsLockedOutAsync(user))
            return EmailVerificationResult.Fail("Too many wrong attempts. Try again later.", 429);

        var result = await _userManager.ConfirmEmailAsync(user, code);
        if (!result.Succeeded)
        {
            await _userManager.AccessFailedAsync(user);
            return EmailVerificationResult.Fail("The code is wrong or has expired.");
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return EmailVerificationResult.Ok("Email verified.");
    }

    private static string EmailHtml(string? name, string code)
    {
        var n = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(name) ? "there" : name.Trim().Split(' ')[0]);

        return $"""
        <div style="font-family:Arial,Helvetica,sans-serif;max-width:480px;margin:auto;color:#20232E">
          <div style="background:#091993;color:#fff;padding:20px 24px;border-radius:14px 14px 0 0">
            <h2 style="margin:0;font-size:20px">Smart School</h2>
          </div>
          <div style="border:1px solid #E6E8F0;border-top:0;padding:24px;border-radius:0 0 14px 14px">
            <p>Hi {n},</p>
            <p>Enter this code in the app to verify your email:</p>
            <p style="background:#F4F5FA;border-radius:10px;padding:14px;text-align:center;font-family:monospace;font-size:28px;letter-spacing:6px"><b>{code}</b></p>
            <p style="color:#6B7280;font-size:13px">The code expires in a few minutes.
               If you didn't ask for it, you can ignore this email.</p>
          </div>
        </div>
        """;
    }
}
