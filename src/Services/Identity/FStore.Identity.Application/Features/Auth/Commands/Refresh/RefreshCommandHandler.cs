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
  private readonly IUserSessionGate _gate;
  private readonly JwtOptions _jwt;

  public RefreshCommandHandler(
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    IRefreshTokenService refreshTokens,
    IUserSessionGate gate,
    IOptions<JwtOptions> jwt)
  {
    _userManager = userManager;
    _tokenService = tokenService;
    _refreshTokens = refreshTokens;
    _gate = gate;
    _jwt = jwt.Value;
  }

  public async Task<AuthSession> Handle(RefreshCommand request, CancellationToken cancellationToken)
  {
    if (string.IsNullOrWhiteSpace(request.RefreshToken))
      throw new UnauthorizedException(Message);

    var userId = await _refreshTokens.FindUserIdAsync(request.RefreshToken, cancellationToken);
    if (userId is null)
      throw new UnauthorizedException(Message);

    // Under the user's row lock, so an admin role change or lock either committed first (and this sees it)
    // or waits for this to commit (and then revokes the token issued here).
    var outcome = await _gate.RunAsync(userId, async ct =>
    {
      var user = await _userManager.FindByIdAsync(userId);
      if (user is null || await _userManager.IsLockedOutAsync(user))
        return RefreshOutcome.Denied;

      // Prepare everything that can fail before the refresh token is claimed and committed.
      var prepared = await SessionFactory.PrepareAsync(user, _userManager, _tokenService, _jwt);
      var rotation = await _refreshTokens.RotateAsync(request.RefreshToken, request.IpAddress, ct);
      return new RefreshOutcome(prepared, rotation);
    }, cancellationToken);

    if (outcome.Prepared is null)
    {
      await _refreshTokens.RevokeFamilyAsync(request.RefreshToken, cancellationToken);
      throw new UnauthorizedException(Message);
    }

    var rotation = outcome.Rotation!;
    if (rotation.Status == RotationStatus.ConcurrentRotation)
      throw new ConflictException("A refresh is already in progress. Retry with the updated session.");

    if (rotation.Status != RotationStatus.Rotated || rotation.Token is null)
      throw new UnauthorizedException(Message);

    return SessionFactory.Complete(outcome.Prepared, rotation.Token);
  }
}

internal sealed record RefreshOutcome(PreparedAuthSession? Prepared, RotationResult? Rotation)
{
  public static readonly RefreshOutcome Denied = new(null, null);
}
