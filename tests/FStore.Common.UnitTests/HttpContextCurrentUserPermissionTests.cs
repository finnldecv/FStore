using System.Security.Claims;
using AwesomeAssertions;
using FStore.Common.Auth;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace FStore.Common.UnitTests;

public class HttpContextCurrentUserPermissionTests
{
  private static HttpContextCurrentUser UserWith(params string[] roles)
  {
    var claims = roles.Select(r => new Claim("role", r)).Append(new Claim("sub", Guid.NewGuid().ToString()));
    var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", "name", "role")) };
    var accessor = Substitute.For<IHttpContextAccessor>();
    accessor.HttpContext.Returns(context);
    return new HttpContextCurrentUser(accessor);
  }

  [Fact]
  public void PermissionsComeFromTheRoleClaims()
  {
    UserWith("Admin").HasPermission(Permissions.ProductsEditAny).Should().BeTrue();
    UserWith("Customer", "Vendor").HasPermission(Permissions.ProductsEditOwn).Should().BeTrue();
    UserWith("Customer", "Vendor").HasPermission(Permissions.ProductsEditAny).Should().BeFalse();
    UserWith("Customer").HasPermission(Permissions.ProductsCreate).Should().BeFalse();
    UserWith().HasPermission(Permissions.ProductsCreate).Should().BeFalse();
  }

  [Fact]
  public void AnonymousHasNoPermissions()
  {
    var accessor = Substitute.For<IHttpContextAccessor>();
    accessor.HttpContext.Returns((HttpContext?)null);

    new HttpContextCurrentUser(accessor).HasPermission(Permissions.ProductsCreate).Should().BeFalse();
  }
}
