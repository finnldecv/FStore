using System.Security.Claims;
using AwesomeAssertions;
using FStore.Common.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Common.UnitTests.Auth;

public class RolePermissionsTests
{
  private const string ValidKey = "dGVzdC1vbmx5LWtleS1mb3ItY29tbW9uLXVuaXQtdGVzdHMhIQ==";

  // The matrix in spec 13 section 3, cell by cell: permission, Admin, Vendor, Customer.
  public static TheoryData<string, bool, bool, bool> Matrix => new()
  {
    { Permissions.ProductsCreate, true, true, false },
    { Permissions.ProductsEditOwn, true, true, false },
    { Permissions.ProductsDeleteOwn, true, true, false },
    { Permissions.ProductsEditAny, true, false, false },
    { Permissions.ProductsDeleteAny, true, false, false },
    { Permissions.OrdersManage, true, false, false },
    { Permissions.UsersManage, true, false, false }
  };

  [Theory]
  [MemberData(nameof(Matrix))]
  public void RoleMatrixMatchesTheSpec(string permission, bool admin, bool vendor, bool customer)
  {
    RolePermissions.HasPermission([AuthPolicies.AdminRole], permission).Should().Be(admin);
    RolePermissions.HasPermission([AuthPolicies.VendorRole], permission).Should().Be(vendor);
    RolePermissions.HasPermission([AuthPolicies.CustomerRole], permission).Should().Be(customer);
  }

  [Fact]
  public void AdminHoldsEveryPermission() =>
    RolePermissions.ForRole(AuthPolicies.AdminRole).Should().BeEquivalentTo(Permissions.All);

  [Fact]
  public void VendorHoldsOnlyCreateEditOwnAndDeleteOwn() =>
    RolePermissions.ForRole(AuthPolicies.VendorRole).Should().BeEquivalentTo(
      [Permissions.ProductsCreate, Permissions.ProductsEditOwn, Permissions.ProductsDeleteOwn]);

  [Fact]
  public void MultiRoleUserGetsTheUnion()
  {
    var set = RolePermissions.ForRoles([AuthPolicies.VendorRole, AuthPolicies.CustomerRole]);

    set.Should().BeEquivalentTo(RolePermissions.ForRole(AuthPolicies.VendorRole));
    RolePermissions.ForRoles([AuthPolicies.VendorRole, AuthPolicies.AdminRole])
      .Should().BeEquivalentTo(Permissions.All);
  }

  [Theory]
  [InlineData("Superuser")]
  [InlineData("admin")] // wrong case is a different role: deny by default
  [InlineData("")]
  [InlineData(null)]
  [InlineData(AuthPolicies.ServiceRole)]
  [InlineData(AuthPolicies.CustomerRole)]
  public void UnknownServiceAndCustomerRolesGrantNothing(string? role) =>
    RolePermissions.ForRole(role).Should().BeEmpty();

  private static async Task<bool> Authorize(string policy, params string[] roles)
  {
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Jwt:SigningKeyBase64"] = ValidKey, ["Jwt:Issuer"] = "iss", ["Jwt:Audience"] = "aud", ["Jwt:AccessTokenMinutes"] = "15"
    }).Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddFStoreJwtAuth(config);
    await using var sp = services.BuildServiceProvider();

    var identity = new ClaimsIdentity(roles.Select(r => new Claim("role", r)), "test", "name", "role");
    var result = await sp.GetRequiredService<IAuthorizationService>()
      .AuthorizeAsync(new ClaimsPrincipal(identity), policy);
    return result.Succeeded;
  }

  [Fact]
  public async Task EveryPermissionHasAPolicyThatFollowsTheMap()
  {
    foreach (var permission in Permissions.All)
    {
      (await Authorize(permission, AuthPolicies.VendorRole))
        .Should().Be(RolePermissions.ForRole(AuthPolicies.VendorRole).Contains(permission), permission);
      (await Authorize(permission, AuthPolicies.AdminRole)).Should().BeTrue(permission);
      (await Authorize(permission, AuthPolicies.CustomerRole)).Should().BeFalse(permission);
      (await Authorize(permission)).Should().BeFalse(permission);
    }
  }

  [Fact]
  public async Task PermissionPolicyRejectsAnonymousCaller()
  {
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Jwt:SigningKeyBase64"] = ValidKey, ["Jwt:Issuer"] = "iss", ["Jwt:Audience"] = "aud", ["Jwt:AccessTokenMinutes"] = "15"
    }).Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddFStoreJwtAuth(config);
    await using var sp = services.BuildServiceProvider();

    var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", AuthPolicies.AdminRole)])); // no auth type
    var result = await sp.GetRequiredService<IAuthorizationService>().AuthorizeAsync(anonymous, Permissions.UsersManage);

    result.Succeeded.Should().BeFalse();
  }

  [Fact]
  public async Task VendorOrAdminAcceptsBothAndRejectsCustomer()
  {
    (await Authorize(AuthPolicies.VendorOrAdmin, AuthPolicies.VendorRole)).Should().BeTrue();
    (await Authorize(AuthPolicies.VendorOrAdmin, AuthPolicies.AdminRole)).Should().BeTrue();
    (await Authorize(AuthPolicies.VendorOrAdmin, AuthPolicies.CustomerRole)).Should().BeFalse();
  }

  [Fact]
  public async Task ExistingPoliciesKeepTheirBehaviour()
  {
    (await Authorize(AuthPolicies.CustomerOrAdmin, AuthPolicies.VendorRole)).Should().BeFalse();
    (await Authorize(AuthPolicies.CustomerOrAdmin, AuthPolicies.VendorRole, AuthPolicies.CustomerRole)).Should().BeTrue();
    (await Authorize(AuthPolicies.AdminOnly, AuthPolicies.VendorRole)).Should().BeFalse();
    (await Authorize(AuthPolicies.AdminOnly, AuthPolicies.AdminRole)).Should().BeTrue();
    (await Authorize(AuthPolicies.Authenticated, AuthPolicies.VendorRole)).Should().BeTrue();
    (await Authorize(AuthPolicies.ServiceOnly, AuthPolicies.ServiceRole)).Should().BeTrue();
    (await Authorize(AuthPolicies.ServiceOnly, AuthPolicies.AdminRole)).Should().BeFalse();
  }
}
