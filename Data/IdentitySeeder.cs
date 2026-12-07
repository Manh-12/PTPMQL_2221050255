using Microsoft.AspNetCore.Identity;
using PTPMQL_MVC.Authorization;
using System.Security.Claims;

namespace PTPMQL_MVC.Data;

public static class IdentitySeeder
{
    private static readonly string[] RoleNames =
    [
        "Administrator",
        "Manager",
        "Lecturer",
        "Employee",
        "Student"
    ];

    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration,
        ILogger logger)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();

        foreach (var roleName in RoleNames)
        {
            if (await roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(new IdentityRole(roleName));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Không thể khởi tạo role {roleName}: " +
                    string.Join("; ", result.Errors.Select(error => error.Description)));
            }
        }

        var managerRole = await roleManager.FindByNameAsync("Manager");
        if (managerRole is not null)
        {
            var managerPermissions = new[]
            {
                "Product:Index",
                "Product:Details",
                "Product:Create",
                "Product:Edit",
                "Product:Delete",
                "Product:DeleteConfirmed",
                "Student:Index",
                "Student:Create",
                "Student:Edit",
                "Student:Delete",
                "Faculty:Index",
                "Faculty:Create",
                "Import:Index",
                "Import:DownloadTemplate",
                "Import:Upload",
                "Import:Preview",
                "Import:Append",
                "Import:Overwrite",
                "Import:Result",
                "Import:DownloadErrorReport"
            };

            var existingClaims = await roleManager.GetClaimsAsync(managerRole);
            foreach (var permission in managerPermissions)
            {
                if (existingClaims.Any(claim =>
                    claim.Type == DynamicPermissionDefaults.ClaimType &&
                    string.Equals(claim.Value, permission, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var claimResult = await roleManager.AddClaimAsync(
                    managerRole,
                    new Claim(DynamicPermissionDefaults.ClaimType, permission));
                if (!claimResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Không thể khởi tạo quyền cho role Manager: " +
                        string.Join("; ", claimResult.Errors.Select(error => error.Description)));
                }
            }
        }

        foreach (var roleName in RoleNames)
        {
            var prefix = roleName == "Administrator"
                ? "BootstrapAdmin"
                : $"BootstrapAccounts:{roleName}";
            var email = configuration[$"{prefix}:Email"];
            var password = configuration[$"{prefix}:Password"];

            if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(password))
            {
                if (roleName == "Administrator")
                {
                    logger.LogWarning(
                        "Chưa cấu hình BootstrapAdmin:Email/Password; các role đã được tạo nhưng tài khoản Administrator chưa được khởi tạo.");
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    $"Cần cấu hình đồng thời {prefix}:Email và {prefix}:Password để khởi tạo role {roleName}.");
            }

            var user = await userManager.FindByEmailAsync(email);
            if (user is null)
            {
                user = new IdentityUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    LockoutEnabled = true
                };

                var createResult = await userManager.CreateAsync(user, password);
                if (!createResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Không thể khởi tạo tài khoản cho role {roleName}: " +
                        string.Join("; ", createResult.Errors.Select(error => error.Description)));
                }
            }

            if (!await userManager.IsInRoleAsync(user, roleName))
            {
                var roleResult = await userManager.AddToRoleAsync(user, roleName);
                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Không thể gán role {roleName} cho tài khoản đã cấu hình: " +
                        string.Join("; ", roleResult.Errors.Select(error => error.Description)));
                }
            }
        }
    }
}
