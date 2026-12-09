using FStore.Identity.Application.Services;
using MediatR;

namespace FStore.Identity.Application.Features.Auth.Commands.Logout;

public class LogoutCommandHandler : IRequestHandler<LogoutCommand>
{
  private readonly IRefreshTokenService _refreshTokens;

  public LogoutCommandHandler(IRefreshTokenService refreshTokens)
  {
    _refreshTokens = refreshTokens;
  }

  public async Task<Unit> Handle(LogoutCommand request, CancellationToken cancellationToken)
  {
    if (!string.IsNullOrWhiteSpace(request.RefreshToken))
      await _refreshTokens.RevokeFamilyAsync(request.RefreshToken, cancellationToken);

    return Unit.Value;
  }
}
