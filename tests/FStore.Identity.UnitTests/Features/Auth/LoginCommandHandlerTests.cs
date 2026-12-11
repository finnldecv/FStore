using AwesomeAssertions;
using FStore.Identity.Application.Features.Auth.Commands.Login;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using FStore.Common.Auth;
using Microsoft.Extensions.Options;
using FStore.Identity.UnitTests.Features;
using NSubstitute;

namespace FStore.Identity.UnitTests.Features.Auth;

public class LoginCommandHandlerTests
{
  private readonly UserManager<ApplicationUser> _userManager;
  private readonly ITokenService _tokenService;
  private readonly IRefreshTokenService _refreshTokens;
  private readonly LoginCommandHandler _handler;

  public LoginCommandHandlerTests()
  {
    _userManager = Substitute.For<UserManager<ApplicationUser>>(
      Substitute.For<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null
    );
    _tokenService = Substitute.For<ITokenService>();
    _refreshTokens = Substitute.For<IRefreshTokenService>();
    _handler = new LoginCommandHandler(_userManager, _tokenService, _refreshTokens, new PassThroughSessionGate(), Options.Create(new JwtOptions { AccessTokenMinutes = 15 }));
  }
  [Fact]
  public async Task HandleWithValidCredentialsReturnsSession()
  {
    var user = new ApplicationUser { Id = "u1", Email = "test@test.com", UserName = "test@test.com" };

    _userManager.FindByEmailAsync("test@test.com").Returns(user);
    _userManager.FindByIdAsync("u1").Returns(user);
    _refreshTokens.IssueAsync("u1", "1.2.3.4", Arg.Any<CancellationToken>())
      .Returns(new IssuedRefreshToken("raw-refresh", DateTime.UtcNow.AddDays(7)));
    _userManager.CheckPasswordAsync(user, "Password123!").Returns(true);
    _userManager.GetRolesAsync(user).Returns(new List<string> { "Customer" });
    _tokenService.GenerateToken(
        Arg.Any<string>(),
        Arg.Any<string>(),
        Arg.Any<string>(),
        Arg.Any<IList<string>>()
    ).Returns("fake-jwt-token");

    var result = await _handler.Handle(new LoginCommand("test@test.com", "Password123!") { IpAddress = "1.2.3.4" }, CancellationToken.None);

    result.AccessToken.Should().Be("fake-jwt-token");
    result.RefreshToken.Should().Be("raw-refresh");
    result.User.Roles.Should().Contain("Customer");
    result.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(15), TimeSpan.FromSeconds(10));
  }

  [Fact]
  public async Task HandleWithWrongPasswordThrowsException()
  {
    var user = new ApplicationUser { Email = "test@test.com" };

    _userManager.FindByEmailAsync("test@test.com").Returns(user);
    _userManager.CheckPasswordAsync(user, "WrongPassword").Returns(false);

    var act = () => _handler.Handle(new LoginCommand("test@test.com", "WrongPassword"), CancellationToken.None);

    await act.Should().ThrowAsync<FStore.Common.Exceptions.UnauthorizedException>().WithMessage("Invalid email or password.");
    await _refreshTokens.DidNotReceiveWithAnyArgs().IssueAsync(default!, default, default);
  }

  [Fact]
  public async Task HandleWithLockedUserIsUnauthorizedAndIssuesNothing()
  {
    var user = new ApplicationUser { Id = "u1", Email = "test@test.com", UserName = "test@test.com" };
    _userManager.FindByEmailAsync("test@test.com").Returns(user);
    _userManager.FindByIdAsync("u1").Returns(user);
    _userManager.CheckPasswordAsync(user, "Password123!").Returns(true);
    _userManager.IsLockedOutAsync(user).Returns(true);

    var act = () => _handler.Handle(new LoginCommand("test@test.com", "Password123!"), CancellationToken.None);

    await act.Should().ThrowAsync<FStore.Common.Exceptions.UnauthorizedException>();
    await _refreshTokens.DidNotReceiveWithAnyArgs().IssueAsync(default!, default, default);
  }
}
