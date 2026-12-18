using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using UserManagementApi.Configuration;
using UserManagementApi.DTOs.Auth.Roles;
using UserManagementApi.Models;

namespace UserManagementApi.Services;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<User>>();
        var config = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>()
                             .CreateLogger("IdentitySeeder");

        // ---------------- roles ----------------
        string[] roles =
        {
            Roles.SuperAdmin,
            Roles.Admin,
            Roles.Teacher,
            Roles.Student,
            Roles.Parent,
        };

        foreach (var role in roles)
        {
            if (await roleManager.RoleExistsAsync(role)) continue;

            var roleResult = await roleManager.CreateAsync(new IdentityRole(role));
            if (!roleResult.Succeeded)
                throw new Exception($"Failed to create role {role}: " + Errors(roleResult));
        }

        // ---------------- super admins ----------------
        // 1. The original one (SeedAdminSettings section).
        var primary = services.GetRequiredService<IOptions<SeedAdminSettings>>().Value;
        await EnsureSuperAdminAsync(userManager, logger, primary.Email, primary.FullName, primary.Password);

        // 2. Any extra ones (AdditionalSuperAdmins list).
        var extras = config.GetSection("AdditionalSuperAdmins").Get<List<SeedAdminSettings>>() ?? [];
        foreach (var extra in extras)
        {
            await EnsureSuperAdminAsync(userManager, logger, extra.Email, extra.FullName, extra.Password);
        }
    }

    /// Creates the account if it doesn't exist and makes sure it is a
    /// SuperAdmin. An existing account's password is never changed.
    private static async Task EnsureSuperAdminAsync(
        UserManager<User> userManager,
        ILogger logger,
        string? email,
        string? fullName,
        string? password)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        email = email.Trim();

        var user = await userManager.FindByEmailAsync(email);

        if (user == null)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                logger.LogWarning("SEED: skipped super admin {Email}: no password set", email);
                return;
            }

            user = new User
            {
                Id = Guid.NewGuid().ToString(),
                UserName = email,
                Email = email,
                FullName = string.IsNullOrWhiteSpace(fullName) ? "Super Admin" : fullName.Trim(),
                EmailConfirmed = true,
            };

            var created = await userManager.CreateAsync(user, password);
            if (!created.Succeeded)
                throw new Exception($"Failed to create super admin {email}: " + Errors(created));

            logger.LogInformation("SEED: created super admin {Email}", email);
        }

        if (!await userManager.IsInRoleAsync(user, Roles.SuperAdmin))
        {
            var added = await userManager.AddToRoleAsync(user, Roles.SuperAdmin);
            if (!added.Succeeded)
                throw new Exception($"Failed to make {email} a super admin: " + Errors(added));

            logger.LogInformation("SEED: {Email} is now a super admin", email);
        }
    }

    private static string Errors(IdentityResult result) =>
        string.Join(", ", result.Errors.Select(e => e.Description));
}