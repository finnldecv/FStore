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
    var roles = await userManager.GetRolesAsync(user);
    var accessToken = await tokenService.GenerateToken(user.Id, user.Email!, user.UserName!, roles);
    var expiresAt = DateTime.UtcNow.AddMinutes(jwt.AccessTokenMinutes);

    return new AuthSession(
      accessToken,
      expiresAt,
      new AuthUserDto(user.Id, user.Email!, user.UserName!, roles.ToList()),
      refresh.Token,
      refresh.ExpiresAt);
  }
}
