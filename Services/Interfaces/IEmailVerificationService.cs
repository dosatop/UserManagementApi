namespace UserManagementApi.Services.Interfaces;

public record EmailVerificationResult(bool Success, string Message, int Status = 200)
{
    public static EmailVerificationResult Ok(string message) => new(true, message);
    public static EmailVerificationResult Fail(string message, int status = 400) => new(false, message, status);
}

public interface IEmailVerificationService
{
    /// Emails a 6-digit code to the user's own address.
    Task<EmailVerificationResult> SendCodeAsync(string userId, CancellationToken ct = default);

    /// Checks the code and marks the email as verified.
    Task<EmailVerificationResult> VerifyAsync(string userId, string? code);
}
