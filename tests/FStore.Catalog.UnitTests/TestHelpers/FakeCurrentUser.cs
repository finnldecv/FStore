using FStore.Common.Auth;

namespace FStore.Catalog.UnitTests.TestHelpers;

/// <summary>A caller with fixed roles, using the real role-to-permission map.</summary>
public sealed class FakeCurrentUser : ICurrentUser
{
  private readonly string[] _roles;

  public FakeCurrentUser(Guid? userId = null, params string[] roles)
  {
    UserId = userId ?? Guid.NewGuid();
    _roles = roles;
  }

  public Guid UserId { get; }
  public bool IsAdmin => _roles.Contains(AuthPolicies.AdminRole);
  public bool HasPermission(string permission) => RolePermissions.HasPermission(_roles, permission);

  public static FakeCurrentUser Admin() => new(null, AuthPolicies.AdminRole);
  public static FakeCurrentUser Vendor(Guid? id = null) => new(id, AuthPolicies.CustomerRole, AuthPolicies.VendorRole);
  public static FakeCurrentUser Customer(Guid? id = null) => new(id, AuthPolicies.CustomerRole);
}
