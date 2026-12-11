namespace FStore.Common.Auth;

/// <summary>
/// The single source of truth for "which role may do what". A user's permissions are the union of
/// their roles' permissions. A role that is not in the map grants nothing (deny by default).
/// </summary>
public static class RolePermissions
{
  private static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Map =
    new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
      [AuthPolicies.AdminRole] = new HashSet<string>(Permissions.All, StringComparer.Ordinal),
      [AuthPolicies.VendorRole] = new HashSet<string>(StringComparer.Ordinal)
      {
        Permissions.ProductsCreate,
        Permissions.ProductsEditOwn,
        Permissions.ProductsDeleteOwn
      },
      // Customers and the internal Service role hold no user permissions.
      [AuthPolicies.CustomerRole] = new HashSet<string>(StringComparer.Ordinal),
      [AuthPolicies.ServiceRole] = new HashSet<string>(StringComparer.Ordinal)
    };

  public static IReadOnlySet<string> ForRole(string? role) =>
    role is not null && Map.TryGetValue(role, out var permissions) ? permissions : EmptySet;

  public static IReadOnlySet<string> ForRoles(IEnumerable<string> roles)
  {
    var result = new HashSet<string>(StringComparer.Ordinal);
    foreach (var role in roles) result.UnionWith(ForRole(role));
    return result;
  }

  public static bool HasPermission(IEnumerable<string> roles, string permission) =>
    roles.Any(role => ForRole(role).Contains(permission));

  private static readonly IReadOnlySet<string> EmptySet = new HashSet<string>();
}
