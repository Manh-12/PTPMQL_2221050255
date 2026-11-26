namespace PTPMQL_MVC.Authorization;

public static class DynamicPermissionDefaults
{
    public const string PolicyName = "DynamicPermission";
    public const string ClaimType = "Permission";
    public const string ClaimSeparator = ":";

    public static string GetPermissionKey(string controller, string action)
    {
        return $"{controller}{ClaimSeparator}{action}";
    }
}
