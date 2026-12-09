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

    var userId = await _refreshTokens.FindUserIdAsync(request.RefreshToken, cancellationToken);
    if (userId is null)
      throw new UnauthorizedException(Message);

    var user = await _userManager.FindByIdAsync(userId);
    if (user is null || await _userManager.IsLockedOutAsync(user))
    {
      await _refreshTokens.RevokeFamilyAsync(request.RefreshToken, cancellationToken);
      throw new UnauthorizedException(Message);
    }

    // Prepare everything that can fail before the refresh token is claimed and committed.
    var prepared = await SessionFactory.PrepareAsync(user, _userManager, _tokenService, _jwt);
    var rotation = await _refreshTokens.RotateAsync(request.RefreshToken, request.IpAddress, cancellationToken);

    if (rotation.Status == RotationStatus.ConcurrentRotation)
      throw new ConflictException("A refresh is already in progress. Retry with the updated session.");

    if (rotation.Status != RotationStatus.Rotated || rotation.Token is null)
      throw new UnauthorizedException(Message);

    return SessionFactory.Complete(prepared, rotation.Token);
  }
}
