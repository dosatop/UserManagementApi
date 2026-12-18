namespace UserManagementApi.Services.Interfaces;

// Sends transactional emails (password resets, etc.).
public interface IEmailService
{
    /// Returns null on success, or a short error message.
    Task<string?> SendAsync(string to, string subject, string html, CancellationToken ct = default);
}

