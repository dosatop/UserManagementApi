namespace UserManagementApi.Services.Interfaces;

public record ResetPasswordRequest(string? NewPassword, bool SendEmail = true);

public record PasswordResetResult(
    bool Success,
    object? Data = null,
    string? Error = null,
    int Status = 200)
{
    public static PasswordResetResult Ok(object data) => new(true, data);
    public static PasswordResetResult Fail(string error, int status = 400) => new(false, null, error, status);
}

public interface IPasswordResetService
{
    /// [id] can be the account's user id, or a student / teacher / parent
    /// profile id (whatever the admin pages already have).
    Task<PasswordResetResult> ResetAsync(string callerUserId, string id, ResetPasswordRequest request);
}
