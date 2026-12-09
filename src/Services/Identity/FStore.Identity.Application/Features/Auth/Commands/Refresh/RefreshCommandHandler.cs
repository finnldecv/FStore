using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FStore.Identity.Application.Features.Auth.Commands.Refresh;

public class RefreshCommandHandler : IRequestHandler<RefreshCommand, AuthSession>
{
  private const string Message = "Your session has expired. Please log in again.";

  private readonly UserManager<ApplicationUser> _userManager;
  private readonly ITokenService _tokenService;
  private readonly IRefreshTokenService _refreshTokens;
  private readonly JwtOptions _jwt;

  public RefreshCommandHandler(
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    IRefreshTokenService refreshTokens,
    IOptions<JwtOptions> jwt)
  {
    _userManager = userManager;
    _tokenService = tokenService;
    _refreshTokens = refreshTokens;
    _jwt = jwt.Value;
  }

  public async Task<AuthSession> Handle(RefreshCommand request, CancellationToken cancellationToken)
  {
    if (string.IsNullOrWhiteSpace(request.RefreshToken))
      throw new UnauthorizedException(Message);

    var rotation = await _refreshTokens.RotateAsync(request.RefreshToken, request.IpAddress, cancellationToken);

    if (rotation.Status != RotationStatus.Rotated || rotation.Token is null || rotation.UserId is null)
      throw new UnauthorizedException(Message);

    // A deleted or locked-out user can no longer refresh. Their new token is revoked straight away.
    var user = await _userManager.FindByIdAsync(rotation.UserId);
    if (user is null || await _userManager.IsLockedOutAsync(user))
    {
      await _refreshTokens.RevokeFamilyAsync(rotation.Token.Token, cancellationToken);
      throw new UnauthorizedException(Message);
    }

    return await SessionFactory.CreateAsync(user, rotation.Token, _userManager, _tokenService, _jwt);
  }
}
