using System.ComponentModel.DataAnnotations;

namespace PTPMQL_MVC.ViewModels;

public sealed class RoleEditViewModel
{
    public string Id { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên Role.")]
    [StringLength(256, ErrorMessage = "Tên Role không được vượt quá 256 ký tự.")]
    [Display(Name = "Tên Role")]
    public string Name { get; set; } = "";
}

public sealed class RoleDetailsViewModel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int UserCount { get; set; }
}

public sealed class RolePermissionsViewModel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public IReadOnlyList<ControllerActionPermissionViewModel> Permissions { get; set; }
        = Array.Empty<ControllerActionPermissionViewModel>();
}

public sealed class ControllerActionPermissionViewModel
{
    public string Key { get; set; } = "";
    public string Controller { get; set; } = "";
    public string Action { get; set; } = "";
    public bool Granted { get; set; }
}
