using AwesomeAssertions;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.Identity.Application.Features.Auth.Commands.Logout;
using FStore.Identity.Application.Features.Auth.Commands.Refresh;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using FStore.Identity.UnitTests.Features;
using NSubstitute;

namespace FStore.Identity.UnitTests.Features.Auth;

public class RefreshAndLogoutHandlerTests
{
  private readonly UserManager<ApplicationUser> _userManager = Substitute.For<UserManager<ApplicationUser>>(
    Substitute.For<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);
  private readonly ITokenService _tokenService = Substitute.For<ITokenService>();
  private readonly IRefreshTokenService _refreshTokens = Substitute.For<IRefreshTokenService>();
  private readonly RefreshCommandHandler _handler;
  private readonly ApplicationUser _user = new() { Id = "u1", Email = "a@b.com", UserName = "a@b.com" };

  public RefreshAndLogoutHandlerTests()
  {
    _handler = new RefreshCommandHandler(_userManager, _tokenService, _refreshTokens, new PassThroughSessionGate(), Options.Create(new JwtOptions()));
    _tokenService.GenerateToken(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IList<string>>()).Returns("new-access");
    _userManager.GetRolesAsync(_user).Returns(new List<string> { "Customer" });
  }

  private void SetupUserId() =>
    _refreshTokens
      .FindUserIdAsync("raw", Arg.Any<CancellationToken>())
      .Returns("u1");

  private void SetRotation(RotationResult result) =>
    _refreshTokens.RotateAsync("raw", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(result);

  [Fact]
  public async Task ValidRotationReturnsNewAccessAndRefreshToken()
  {
    SetupUserId();
    SetRotation(new RotationResult(RotationStatus.Rotated, "u1", new IssuedRefreshToken("next", DateTime.UtcNow.AddDays(7))));
    _userManager.FindByIdAsync("u1").Returns(_user);

    var result = await _handler.Handle(new RefreshCommand("raw", null), CancellationToken.None);

    result.AccessToken.Should().Be("new-access");
    result.RefreshToken.Should().Be("next");
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  public async Task MissingCookieIsUnauthorizedWithoutTouchingTheStore(string? token)
  {
    var act = () => _handler.Handle(new RefreshCommand(token, null), CancellationToken.None);

    await act.Should().ThrowAsync<UnauthorizedException>();
    await _refreshTokens.DidNotReceiveWithAnyArgs().RotateAsync(default!, default, default);
  }

  [Theory]
  [InlineData(RotationStatus.Invalid)]
  [InlineData(RotationStatus.Reuse)]
  public async Task InvalidOrReusedTokenIsUnauthorized(RotationStatus status)
  {
    SetupUserId();
    SetRotation(new RotationResult(status));
    _userManager.FindByIdAsync("u1").Returns(_user);

    var act = () => _handler.Handle(new RefreshCommand("raw", null), CancellationToken.None);

    await act.Should().ThrowAsync<UnauthorizedException>();
  }

  [Fact]
  public async Task LockedOutUserCannotRefreshAndTheFamilyIsRevoked()
  {
    SetupUserId();
    _userManager.FindByIdAsync("u1").Returns(_user);
    _userManager.IsLockedOutAsync(_user).Returns(true);

    var act = () => _handler.Handle(new RefreshCommand("raw", null), CancellationToken.None);

    await act.Should().ThrowAsync<UnauthorizedException>();
    await _refreshTokens.Received(1).RevokeFamilyAsync("raw", Arg.Any<CancellationToken>());
    await _refreshTokens.DidNotReceiveWithAnyArgs().RotateAsync(default!, default, default);
  }

  [Fact]
  public async Task DeletedUserCannotRefresh()
  {
    SetupUserId();
    _userManager.FindByIdAsync("u1").Returns((ApplicationUser?)null);

    var act = () => _handler.Handle(new RefreshCommand("raw", null), CancellationToken.None);

    await act.Should().ThrowAsync<UnauthorizedException>();
    await _refreshTokens.Received(1).RevokeFamilyAsync("raw", Arg.Any<CancellationToken>());
    await _refreshTokens.DidNotReceiveWithAnyArgs().RotateAsync(default!, default, default);
  }

  [Fact]
  public async Task SessionPreparationFailureDoesNotRotateTheRefreshToken()
  {
    SetupUserId();
    _userManager.FindByIdAsync("u1").Returns(_user);
    _userManager.GetRolesAsync(_user)
      .Returns(_ => Task.FromException<IList<string>>(new InvalidOperationException("Role store unavailable")));

    var act = () => _handler.Handle(new RefreshCommand("raw", null), CancellationToken.None);

    await act.Should().ThrowAsync<InvalidOperationException>();
    await _refreshTokens.DidNotReceiveWithAnyArgs().RotateAsync(default!, default, default);
  }

  [Fact]
  public async Task ConcurrentRotationReturnsConflictWithoutRevokingTheSession()
  {
    SetupUserId();
    SetRotation(new RotationResult(RotationStatus.ConcurrentRotation));
    _userManager.FindByIdAsync("u1").Returns(_user);

    var act = () => _handler.Handle(new RefreshCommand("raw", null), CancellationToken.None);

    await act.Should().ThrowAsync<ConflictException>();
    await _refreshTokens.DidNotReceiveWithAnyArgs().RevokeFamilyAsync(default!, default);
  }

  [Fact]
  public async Task LogoutRevokesTheFamilyAndIgnoresAMissingCookie()
  {
    var logout = new LogoutCommandHandler(_refreshTokens);

    await logout.Handle(new LogoutCommand("raw"), CancellationToken.None);
    await logout.Handle(new LogoutCommand(null), CancellationToken.None);

    await _refreshTokens.Received(1).RevokeFamilyAsync("raw", Arg.Any<CancellationToken>());
    await _refreshTokens.Received(1).RevokeFamilyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
  }
}
