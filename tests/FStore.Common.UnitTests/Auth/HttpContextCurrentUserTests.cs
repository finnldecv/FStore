using System.Security.Claims;
using AwesomeAssertions;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace FStore.Common.UnitTests.Auth;

public class HttpContextCurrentUserTests
{
  private static HttpContextCurrentUser For(params Claim[] claims)
  {
    var identity = new ClaimsIdentity(claims, "Test", "name", "role");
    var accessor = Substitute.For<IHttpContextAccessor>();
    accessor.HttpContext.Returns(new DefaultHttpContext { User = new ClaimsPrincipal(identity) });
    return new HttpContextCurrentUser(accessor);
  }

  [Fact]
  public void UserIdReadsTheSubClaim()
  {
    var id = Guid.NewGuid();

    For(new Claim("sub", id.ToString())).UserId.Should().Be(id);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("not-a-guid")]
  public void MissingOrInvalidSubThrowsUnauthorized(string? sub)
  {
    var user = sub is null ? For() : For(new Claim("sub", sub));

    var act = () => user.UserId;

    act.Should().Throw<UnauthorizedException>();
  }

  [Fact]
  public void NoHttpContextThrowsUnauthorized()
  {
    var accessor = Substitute.For<IHttpContextAccessor>();
    accessor.HttpContext.Returns((HttpContext?)null);

    var act = () => new HttpContextCurrentUser(accessor).UserId;

    act.Should().Throw<UnauthorizedException>();
  }

  [Fact]
  public void IsAdminFollowsTheRoleClaim()
  {
    For(new Claim("sub", Guid.NewGuid().ToString()), new Claim("role", "Admin")).IsAdmin.Should().BeTrue();
    For(new Claim("sub", Guid.NewGuid().ToString()), new Claim("role", "Customer")).IsAdmin.Should().BeFalse();
  }
}
