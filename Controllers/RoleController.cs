using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PTPMQL_MVC.ViewModels;
using PTPMQL_MVC.Authorization;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace PTPMQL_MVC.Controllers;

[Authorize(Policy = DynamicPermissionDefaults.PolicyName)]
public sealed class RoleController(
    RoleManager<IdentityRole> roleManager,
    UserManager<IdentityUser> userManager,
    IActionDescriptorCollectionProvider actionDescriptorProvider) : Controller
{
    private const string AdministratorRoleName = "Administrator";

    [HttpGet]
    public async Task<IActionResult> Index(string? keyword, int page = 1, int pageSize = 10)
    {
        var roles = roleManager.Roles.AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            roles = roles.Where(role =>
                role.Name != null &&
                role.Name.Contains(search));
        }

        roles = roles.OrderBy(role => role.Name);
        pageSize = pageSize is 10 or 20 or 50 ? pageSize : 10;

        var totalCount = await roles.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);

        var items = await roles
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(role => new RoleDetailsViewModel
            {
                Id = role.Id,
                Name = role.Name ?? ""
            })
            .ToListAsync();

        foreach (var item in items)
        {
            item.UserCount = (await userManager.GetUsersInRoleAsync(item.Name)).Count;
        }

        ViewBag.Keyword = keyword;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalCount = totalCount;
        ViewBag.TotalPages = totalPages;

        return View(items);
    }

    [HttpGet]
    public IActionResult Create(bool modal = false)
    {
        var model = new RoleEditViewModel();
        return modal ? PartialView("_RoleModalForm", model) : View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RoleEditViewModel model)
    {
        var normalizedName = model.Name?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            ModelState.AddModelError(nameof(model.Name), "Vui lòng nhập tên Role.");
        }
        else
        {
            model.Name = normalizedName;
        }

        if (!ModelState.IsValid)
        {
            return AjaxFormResult(model);
        }

        if (await roleManager.RoleExistsAsync(normalizedName!))
        {
            ModelState.AddModelError(nameof(model.Name), "Tên Role đã tồn tại.");
            return AjaxFormResult(model);
        }

        if (string.Equals(normalizedName, AdministratorRoleName, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(model.Name),
                "Role Administrator là Role hệ thống bắt buộc và đã được khởi tạo.");
            return AjaxFormResult(model);
        }

        var result = await roleManager.CreateAsync(new IdentityRole(normalizedName!));
        if (!result.Succeeded)
        {
            AddIdentityErrors(result);
            return AjaxFormResult(model);
        }

        if (IsAjaxRequest())
        {
            var role = await roleManager.FindByNameAsync(normalizedName!);
            return Json(new
            {
                success = true,
                message = $"Đã thêm Role \"{model.Name}\".",
                role = new { id = role!.Id, name = role.Name, userCount = 0 }
            });
        }

        TempData["RoleMessage"] = $"Đã thêm Role \"{model.Name}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string? id, bool modal = false)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        var role = await roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (string.Equals(role.Name, AdministratorRoleName, StringComparison.OrdinalIgnoreCase))
        {
            if (IsAjaxRequest())
            {
                return StatusCode(StatusCodes.Status409Conflict,
                    "Role Administrator là Role hệ thống bắt buộc và không được đổi tên.");
            }

            TempData["RoleError"] = "Role Administrator là Role hệ thống bắt buộc và không được đổi tên.";
            return RedirectToAction(nameof(Index));
        }

        var model = new RoleEditViewModel
        {
            Id = role.Id,
            Name = role.Name ?? ""
        };

        return modal ? PartialView("_RoleModalForm", model) : View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, RoleEditViewModel model)
    {
        if (id != model.Id)
        {
            return NotFound();
        }

        var normalizedName = model.Name?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            ModelState.AddModelError(nameof(model.Name), "Vui lòng nhập tên Role.");
        }
        else
        {
            model.Name = normalizedName;
        }

        if (!ModelState.IsValid)
        {
            return AjaxFormResult(model);
        }

        var role = await roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (string.Equals(role.Name, AdministratorRoleName, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(model.Name),
                "Role Administrator là Role hệ thống bắt buộc và không được đổi tên.");
            return AjaxFormResult(model);
        }

        var existing = await roleManager.FindByNameAsync(normalizedName!);
        if (existing is not null &&
            !string.Equals(existing.Id, role.Id, StringComparison.Ordinal))
        {
            ModelState.AddModelError(nameof(model.Name), "Tên Role đã tồn tại.");
            return AjaxFormResult(model);
        }

        role.Name = model.Name;
        var result = await roleManager.UpdateAsync(role);
        if (!result.Succeeded)
        {
            AddIdentityErrors(result);
            return AjaxFormResult(model);
        }

        if (IsAjaxRequest())
        {
            var userCount = (await userManager.GetUsersInRoleAsync(role.Name!)).Count;
            return Json(new
            {
                success = true,
                message = $"Đã cập nhật Role thành \"{model.Name}\".",
                role = new { id = role.Id, name = role.Name, userCount }
            });
        }

        TempData["RoleMessage"] = $"Đã cập nhật Role thành \"{model.Name}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Details(string? id, bool modal = false)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        var role = await roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        var model = new RoleDetailsViewModel
        {
            Id = role.Id,
            Name = role.Name ?? "",
            UserCount = (await userManager.GetUsersInRoleAsync(role.Name!)).Count
        };

        return modal ? PartialView("_RoleDetails", model) : View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Permissions(string? id, bool modal = false)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        var role = await roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        var roleClaims = await roleManager.GetClaimsAsync(role);
        var grantedKeys = roleClaims
            .Where(claim => claim.Type == DynamicPermissionDefaults.ClaimType)
            .Select(claim => claim.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var permissions = actionDescriptorProvider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(descriptor =>
                descriptor.ControllerTypeInfo.Assembly == typeof(RoleController).Assembly &&
                !descriptor.MethodInfo.IsSpecialName)
            .Select(descriptor => descriptor.ControllerName + ":" + descriptor.ActionName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .Select(key =>
            {
                var parts = key.Split(':', 2);
                return new ControllerActionPermissionViewModel
                {
                    Key = key,
                    Controller = parts[0],
                    Action = parts.Length > 1 ? parts[1] : "",
                    Granted = grantedKeys.Contains(key)
                };
            })
            .ToList();

        var model = new RolePermissionsViewModel
        {
            Id = role.Id,
            Name = role.Name ?? "",
            Permissions = permissions
        };

        return modal
            ? PartialView("_RolePermissions", model)
            : View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePermissions(
        string id,
        string[]? selectedPermissions)
    {
        var role = await roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (string.Equals(role.Name, AdministratorRoleName, StringComparison.OrdinalIgnoreCase))
        {
            return RoleDeleteError(
                "Role Administrator luôn có toàn quyền và không cần gán quyền thủ công.");
        }

        var availableKeys = actionDescriptorProvider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(descriptor =>
                descriptor.ControllerTypeInfo.Assembly == typeof(RoleController).Assembly &&
                !descriptor.MethodInfo.IsSpecialName)
            .Select(descriptor =>
                DynamicPermissionDefaults.GetPermissionKey(
                    descriptor.ControllerName,
                    descriptor.ActionName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var validPermissions = (selectedPermissions ?? Array.Empty<string>())
            .Where(permission => availableKeys.Contains(permission))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var existingClaims = await roleManager.GetClaimsAsync(role);
        foreach (var claim in existingClaims.Where(claim =>
                     claim.Type == DynamicPermissionDefaults.ClaimType).ToList())
        {
            var removeResult = await roleManager.RemoveClaimAsync(role, claim);
            if (!removeResult.Succeeded)
            {
                return RoleDeleteError(
                    "Không thể thu hồi quyền: " +
                    string.Join("; ", removeResult.Errors.Select(error => error.Description)));
            }
        }

        foreach (var permission in validPermissions)
        {
            var addResult = await roleManager.AddClaimAsync(
                role,
                new System.Security.Claims.Claim(
                    DynamicPermissionDefaults.ClaimType,
                    permission));
            if (!addResult.Succeeded)
            {
                return RoleDeleteError(
                    "Không thể cấp quyền: " +
                    string.Join("; ", addResult.Errors.Select(error => error.Description)));
            }
        }

        if (IsAjaxRequest())
        {
            return Json(new
            {
                success = true,
                message = $"Đã cập nhật quyền cho Role \"{role.Name}\".",
                permissionCount = validPermissions.Count
            });
        }

        TempData["RoleMessage"] = $"Đã cập nhật quyền cho Role \"{role.Name}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var role = await roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (string.Equals(role.Name, AdministratorRoleName, StringComparison.OrdinalIgnoreCase))
        {
            return RoleDeleteError("Role Administrator là Role hệ thống bắt buộc và không thể xóa.");
        }

        var users = await userManager.GetUsersInRoleAsync(role.Name!);
        if (users.Count > 0)
        {
            return RoleDeleteError(
                $"Không thể xóa Role \"{role.Name}\" vì đang được gán cho {users.Count} người dùng.");
        }

        var result = await roleManager.DeleteAsync(role);
        if (!result.Succeeded)
        {
            return RoleDeleteError(
                "Không thể xóa Role: " +
                string.Join("; ", result.Errors.Select(error => error.Description)));
        }

        if (IsAjaxRequest())
        {
            return Json(new { success = true, message = $"Đã xóa Role \"{role.Name}\"." });
        }

        TempData["RoleMessage"] = $"Đã xóa Role \"{role.Name}\".";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult AjaxFormResult(RoleEditViewModel model)
    {
        if (IsAjaxRequest())
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return PartialView("_RoleModalForm", model);
        }

        return View(model);
    }

    private IActionResult RoleDeleteError(string message)
    {
        if (IsAjaxRequest())
        {
            return StatusCode(StatusCodes.Status409Conflict, new { success = false, message });
        }

        TempData["RoleError"] = message;
        return RedirectToAction(nameof(Index));
    }

    private bool IsAjaxRequest()
    {
        return string.Equals(
            Request.Headers.XRequestedWith,
            "XMLHttpRequest",
            StringComparison.OrdinalIgnoreCase);
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }
}
