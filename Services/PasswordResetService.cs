using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UserManagementApi.Data;
using UserManagementApi.DTOs.Auth.Roles;
using UserManagementApi.Models;
using UserManagementApi.Services.Interfaces;

namespace UserManagementApi.Services;

// ====================================================================
// ADMIN PASSWORD RESET
// ====================================================================
// • School admin → students, teachers and parents of THEIR school.
// • Super admin  → anyone, including school admins.
// • Nobody resets their own password here, and no one can reset a
//   super admin through this endpoint.
//
// A strong temporary password is generated unless the admin types one.
// It is emailed to the user and also returned to the admin,
// so they can hand it over if the email doesn't arrive.
// Every saved login (refresh token) of that user is signed out.
//
// Register in Program.cs:
//   builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();

public class PasswordResetService(
    ApplicationDbContext context,
    UserManager<User> userManager,
    IEmailService email,
    ILogger<PasswordResetService> logger) : IPasswordResetService
{
    private readonly ApplicationDbContext _context = context;
    private readonly UserManager<User> _userManager = userManager;
    private readonly IEmailService _email = email;
    private readonly ILogger<PasswordResetService> _logger = logger;

    public async Task<PasswordResetResult> ResetAsync(string callerUserId, string id, ResetPasswordRequest request)
    {
        var caller = await _userManager.FindByIdAsync(callerUserId);
        if (caller == null) return PasswordResetResult.Fail("Please sign in again.", 401);

        var target = await FindTargetAsync(id);
        if (target == null) return PasswordResetResult.Fail("User not found.", 404);

        if (target.Id == caller.Id)
            return PasswordResetResult.Fail("You can't reset your own password here. Ask a super admin.");

        // ---------------- permissions ----------------
        var callerIsSuper = await _userManager.IsInRoleAsync(caller, Roles.SuperAdmin);
        var targetRoles = await _userManager.GetRolesAsync(target);

        if (targetRoles.Contains(Roles.SuperAdmin))
            return PasswordResetResult.Fail("A super admin's password can't be reset here.", 403);

        if (!callerIsSuper)
        {
            if (!await _userManager.IsInRoleAsync(caller, Roles.Admin))
                return PasswordResetResult.Fail("You don't have permission to reset passwords.", 403);

            if (targetRoles.Contains(Roles.Admin))
                return PasswordResetResult.Fail("Only the super admin can reset a school admin's password.", 403);

            var callerSchool = await SchoolOfAsync(caller);
            var targetSchool = await SchoolOfAsync(target);
            if (callerSchool == null || callerSchool != targetSchool)
                return PasswordResetResult.Fail("This user is not in your school.", 403);
        }

        // ---------------- new password ----------------
        var typed = request.NewPassword?.Trim();
        var newPassword = string.IsNullOrEmpty(typed) ? GeneratePassword() : typed;

        // Validate first, so a weak typed password doesn't leave the
        // account without any password.
        foreach (var validator in _userManager.PasswordValidators)
        {
            var check = await validator.ValidateAsync(_userManager, target, newPassword);
            if (!check.Succeeded)
                return PasswordResetResult.Fail(string.Join(" ", check.Errors.Select(e => e.Description)));
        }

        if (await _userManager.HasPasswordAsync(target))
        {
            var removed = await _userManager.RemovePasswordAsync(target);
            if (!removed.Succeeded)
                return PasswordResetResult.Fail(string.Join(" ", removed.Errors.Select(e => e.Description)));
        }

        var added = await _userManager.AddPasswordAsync(target, newPassword);
        if (!added.Succeeded)
            return PasswordResetResult.Fail(string.Join(" ", added.Errors.Select(e => e.Description)));

        // Unlock (in case of too many wrong attempts) and sign out
        // everywhere: old refresh tokens stop working.
        await _userManager.SetLockoutEndDateAsync(target, null);
        await _userManager.ResetAccessFailedCountAsync(target);
        await _userManager.UpdateSecurityStampAsync(target);
        await _context.RefreshTokens.Where(t => t.UserId == target.Id).ExecuteDeleteAsync();

        // ---------------- email ----------------
        string? emailError = null;
        var emailSent = false;

        if (request.SendEmail)
        {
            emailError = await EmailPasswordAsync(target, newPassword, caller.FullName);
            emailSent = emailError == null;
        }

        _logger.LogInformation("PASSWORD RESET: {Caller} reset {Target} (email sent: {Sent})",
            caller.Email, target.Email, emailSent);

        return PasswordResetResult.Ok(new
        {
            userId = target.Id,
            fullName = target.FullName,
            email = target.Email,
            temporaryPassword = newPassword,
            emailSent,
            emailError,
        });
    }

    public async Task<string?> EmailPasswordAsync(User user, string newPassword, string? resetBy)
    {
        if (string.IsNullOrWhiteSpace(user.Email)) return "This user has no email address.";

        try
        {
            return await _email.SendAsync(
                user.Email,
                "Your password has been reset",
                EmailHtml(user.FullName, user.Email, newPassword, resetBy));
        }
        catch (Exception ex)
        {
            // The password is already saved, so report this instead of failing.
            _logger.LogWarning(ex, "PASSWORD RESET: could not email {Target}", user.Email);
            return "The email could not be sent.";
        }
    }

    // ================================================================
    // HELPERS
    // ================================================================

    /// The id may be a user id or a student / teacher / parent profile id.
    private async Task<User?> FindTargetAsync(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user != null) return user;

        if (!Guid.TryParse(id, out var profileId)) return null;

        var userId =
            await _context.StudentProfiles.Where(s => s.Id == profileId).Select(s => s.UserId).FirstOrDefaultAsync()
            ?? await _context.Teachers.Where(t => t.Id == profileId).Select(t => t.UserId).FirstOrDefaultAsync()
            ?? await _context.Parents.Where(p => p.ParentId == profileId).Select(p => p.UserId).FirstOrDefaultAsync();

        return userId == null ? null : await _userManager.FindByIdAsync(userId);
    }

    /// User.SchoolId, or the school on their student / teacher / parent profile.
    private async Task<Guid?> SchoolOfAsync(User user)
    {
        if (user.SchoolId != null) return user.SchoolId;

        return await _context.StudentProfiles.Where(s => s.UserId == user.Id).Select(s => (Guid?)s.SchoolId).FirstOrDefaultAsync()
            ?? await _context.Teachers.Where(t => t.UserId == user.Id).Select(t => (Guid?)t.SchoolId).FirstOrDefaultAsync()
            ?? await _context.Parents.Where(p => p.UserId == user.Id).Select(p => (Guid?)p.SchoolId).FirstOrDefaultAsync();
    }

    /// 10 characters: upper, lower, digit and a symbol, no look-alikes
    /// (0/O, 1/l/I), so it's easy to read out to a student.
    private static string GeneratePassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "@#$%&*!?";
        const string all = upper + lower + digits;

        var chars = new List<char>
        {
            upper[RandomNumberGenerator.GetInt32(upper.Length)],
            upper[RandomNumberGenerator.GetInt32(upper.Length)],
            lower[RandomNumberGenerator.GetInt32(lower.Length)],
            lower[RandomNumberGenerator.GetInt32(lower.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[RandomNumberGenerator.GetInt32(symbols.Length)],
        };
        while (chars.Count < 10) chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);

        // Shuffle
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars.ToArray());
    }

    private static string EmailHtml(string? name, string email, string password, string? resetBy)
    {
        var n = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(name) ? "there" : name.Split(' ')[0]);
        var e = WebUtility.HtmlEncode(email);
        var p = WebUtility.HtmlEncode(password);
        var by = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(resetBy) ? "your school admin" : resetBy);

        return $"""
        <div style="font-family:Arial,Helvetica,sans-serif;max-width:480px;margin:auto;color:#20232E">
          <div style="background:#091993;color:#fff;padding:20px 24px;border-radius:14px 14px 0 0">
            <h2 style="margin:0;font-size:20px">Smart School</h2>
          </div>
          <div style="border:1px solid #E6E8F0;border-top:0;padding:24px;border-radius:0 0 14px 14px">
            <p>Hi {n},</p>
            <p>Your password was reset by <b>{by}</b>. Use these details to log in:</p>
            <table style="background:#F4F5FA;border-radius:10px;padding:14px;width:100%">
              <tr><td style="color:#6B7280">Email</td><td><b>{e}</b></td></tr>
              <tr><td style="color:#6B7280">Password</td>
                  <td><b style="font-family:monospace;font-size:18px;letter-spacing:1px">{p}</b></td></tr>
            </table>
            <p style="color:#6B7280;font-size:13px">Keep this password private. If you need a new one,
               or you didn't expect this email, contact your school admin.</p>
          </div>
        </div>
        """;
    }
}
