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
  private readonly JwtOptions _jwt;

  public LoginCommandHandler(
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

  public async Task<AuthSession> Handle(LoginCommand request, CancellationToken cancellationToken)
  {
    var user = await _userManager.FindByEmailAsync(request.Email);

    if (user is null || !await _userManager.CheckPasswordAsync(user, request.Password))
    {
      throw new UnauthorizedException("Invalid email or password.");
    }

    var refresh = await _refreshTokens.IssueAsync(user.Id, request.IpAddress, cancellationToken);
    return await SessionFactory.CreateAsync(user, refresh, _userManager, _tokenService, _jwt);
  }
}
