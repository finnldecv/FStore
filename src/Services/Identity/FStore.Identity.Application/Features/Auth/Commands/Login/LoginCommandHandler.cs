using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FStore.Identity.Application.Features.Auth.Commands.Login;

public class LoginCommandHandler : IRequestHandler<LoginCommand, AuthSession>
{
  private readonly UserManager<ApplicationUser> _userManager;
  private readonly ITokenService _tokenService;
  private readonly IRefreshTokenService _refreshTokens;
  private readonly IUserSessionGate _gate;
  private readonly JwtOptions _jwt;

  public LoginCommandHandler(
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

  public async Task<AuthSession> Handle(LoginCommand request, CancellationToken cancellationToken)
  {
    var user = await _userManager.FindByEmailAsync(request.Email);

    if (user is null || !await _userManager.CheckPasswordAsync(user, request.Password))
    {
      throw new UnauthorizedException("Invalid email or password.");
    }

    // Under the user's row lock: re-read the lock state and the roles, then store the new token family in the same
    // transaction, so the tokens and the stored family match what an admin change that committed earlier left behind.
    return await _gate.RunAsync(user.Id, async ct =>
    {
      var current = await _userManager.FindByIdAsync(user.Id);
      if (current is null || await _userManager.IsLockedOutAsync(current))
        throw new UnauthorizedException("This account is locked.");

      var prepared = await SessionFactory.PrepareAsync(current, _userManager, _tokenService, _jwt);
      var refresh = await _refreshTokens.IssueAsync(current.Id, request.IpAddress, ct);
      return SessionFactory.Complete(prepared, refresh);
    }, cancellationToken);
  }
}
