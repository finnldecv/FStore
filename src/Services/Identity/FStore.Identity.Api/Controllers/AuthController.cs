using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.Identity.Application.Features.Auth;
using FStore.Identity.Application.Features.Auth.Commands.Login;
using FStore.Identity.Application.Features.Auth.Commands.Logout;
using FStore.Identity.Application.Features.Auth.Commands.Refresh;
using FStore.Identity.Application.Features.Auth.Commands.Register;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace FStore.Identity.Application.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
  public const string RefreshCookieName = "fstore_refresh";

  private readonly IMediator _mediator;
  private readonly JwtOptions _jwt;

  public AuthController(IMediator mediator, IOptions<JwtOptions> jwt)
  {
    _mediator = mediator;
    _jwt = jwt.Value;
  }

  [HttpPost("register")]
  public async Task<IActionResult> Register(RegisterCommand command)
  {
    var userId = await _mediator.Send(command);
    return Ok(new { UserId = userId });
  }

  [HttpPost("login")]
  public async Task<IActionResult> Login(LoginCommand command, CancellationToken cancellationToken)
  {
    var session = await _mediator.Send(command with { IpAddress = ClientIp() }, cancellationToken);
    SetRefreshCookie(session);
    return Ok(ToBody(session));
  }

  /// <summary>Reads the refresh cookie (no body, no bearer) and rotates it.</summary>
  [HttpPost("refresh")]
  public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
  {
    try
    {
      var session = await _mediator.Send(new RefreshCommand(Request.Cookies[RefreshCookieName], ClientIp()), cancellationToken);
      SetRefreshCookie(session);
      return Ok(ToBody(session));
    }
    catch (UnauthorizedException ex)
    {
      // Built here instead of thrown to the middleware, because the middleware clears the response headers
      // and the cookie has to be removed.
      DeleteRefreshCookie();
      return Unauthorized(new ProblemDetails
      {
        Status = StatusCodes.Status401Unauthorized,
        Title = "Unauthorized",
        Detail = ex.Message,
        Type = "https://httpstatuses.io/401",
        Instance = Request.Path,
        Extensions = { ["error"] = ex.Message, ["traceId"] = HttpContext.TraceIdentifier }
      });
    }
  }

  [HttpPost("logout")]
  public async Task<IActionResult> Logout(CancellationToken cancellationToken)
  {
    await _mediator.Send(new LogoutCommand(Request.Cookies[RefreshCookieName]), cancellationToken);
    DeleteRefreshCookie();
    return NoContent();
  }

  private static object ToBody(AuthSession session) => new
  {
    accessToken = session.AccessToken,
    expiresAt = session.ExpiresAt,
    user = session.User
  };

  private void SetRefreshCookie(AuthSession session) =>
    Response.Cookies.Append(RefreshCookieName, session.RefreshToken, CookieOptions(session.RefreshExpiresAt));

  private void DeleteRefreshCookie() =>
    Response.Cookies.Delete(RefreshCookieName, CookieOptions(null));

  private CookieOptions CookieOptions(DateTime? expiresAt) => new()
  {
    HttpOnly = true,
    Secure = _jwt.RefreshCookieSecure,
    SameSite = SameSiteMode.Strict,
    Path = _jwt.RefreshCookiePath,
    // Max-Age rather than a clock-dependent Expires.
    MaxAge = expiresAt is null ? null : expiresAt.Value - DateTime.UtcNow,
    IsEssential = true
  };

  /// <summary>
  /// The gateway appends the caller's address to X-Forwarded-For, so the last entry is the nearest proxy's view of the client.
  /// It is only stored for information; nothing decides on it.
  /// </summary>
  private string? ClientIp()
  {
    var forwarded = Request.Headers["X-Forwarded-For"].ToString();
    if (!string.IsNullOrWhiteSpace(forwarded))
      return forwarded.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault();

    return HttpContext.Connection.RemoteIpAddress?.ToString();
  }
}
