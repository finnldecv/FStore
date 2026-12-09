using FStore.Common.Auth;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace FStore.Identity.Application.Features.Auth;

internal static class SessionFactory
{
  public static async Task<AuthSession> CreateAsync(
    ApplicationUser user,
    IssuedRefreshToken refresh,
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    JwtOptions jwt)
  {
    var prepared = await PrepareAsync(user, userManager, tokenService, jwt);
    return Complete(prepared, refresh);
  }

  public static async Task<PreparedAuthSession> PrepareAsync(
    ApplicationUser user,
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    JwtOptions jwt)
  {
    var roles = await userManager.GetRolesAsync(user);
    var accessToken = await tokenService.GenerateToken(user.Id, user.Email!, user.UserName!, roles);
    var expiresAt = DateTime.UtcNow.AddMinutes(jwt.AccessTokenMinutes);

    return new PreparedAuthSession(
      accessToken,
      expiresAt,
      new AuthUserDto(user.Id, user.Email!, user.UserName!, roles.ToList()));
  }

  public static AuthSession Complete(PreparedAuthSession prepared, IssuedRefreshToken refresh) =>
    new(prepared.AccessToken, prepared.ExpiresAt, prepared.User, refresh.Token, refresh.ExpiresAt);
}

internal sealed record PreparedAuthSession(string AccessToken, DateTime ExpiresAt, AuthUserDto User);
