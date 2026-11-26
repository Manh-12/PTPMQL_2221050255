using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Identity;

namespace PTPMQL_MVC.Authorization;

public sealed class DynamicPermissionHandler(
    RoleManager<IdentityRole> roleManager) : AuthorizationHandler<DynamicPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        DynamicPermissionRequirement requirement)
    {
        if (context.Resource is not HttpContext httpContext)
        {
            return;
        }

        var endpoint = httpContext.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is not null)
        {
            context.Succeed(requirement);
            return;
        }

        if (context.User.IsInRole("Administrator"))
        {
            context.Succeed(requirement);
            return;
        }

        if (endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>() is not
            ControllerActionDescriptor descriptor)
        {
            return;
        }

        var permissionKey =
            DynamicPermissionDefaults.GetPermissionKey(
                descriptor.ControllerName,
                descriptor.ActionName);

        var roleNames = context.User.Claims
            .Where(claim => claim.Type == ClaimTypes.Role)
            .Select(claim => claim.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var roleName in roleNames)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is null)
            {
                continue;
            }

            var claims = await roleManager.GetClaimsAsync(role);
            if (claims.Any(claim =>
                claim.Type == DynamicPermissionDefaults.ClaimType &&
                string.Equals(claim.Value, permissionKey, StringComparison.OrdinalIgnoreCase)))
            {
                context.Succeed(requirement);
                return;
            }
        }
    }
}
