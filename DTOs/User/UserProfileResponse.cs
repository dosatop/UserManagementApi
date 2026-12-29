namespace UserManagementApi.DTOs.User;
public class UserProfileResponse
{
    public string? Id { get; set; }
    public string? Email { get; set; }
    public bool EmailVerified { get; set; }
    public string? FullName { get; set; }
    public string? PhoneNumber { get; set; }
    public string? UserName { get; set; }
}