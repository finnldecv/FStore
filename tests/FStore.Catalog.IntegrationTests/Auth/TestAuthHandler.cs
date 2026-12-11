using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FStore.Catalog.IntegrationTests.Auth;

/// <summary>
/// Signs a request in from test headers. With no header the caller is an Admin with a fixed id, as before.
/// <c>X-Test-Anonymous: true</c> sends no identity (401); <c>X-Test-Roles</c> is a comma list ("none" for no role);
/// <c>X-Test-Sub</c> is the user id. Tokens carry <c>role</c> claims, as the real ones do.
/// </summary>
public class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
  public const string RolesHeader = "X-Test-Roles";
  public const string SubHeader = "X-Test-Sub";
  public const string AnonymousHeader = "X-Test-Anonymous";
  public static readonly Guid DefaultAdminId = Guid.Parse("00000000-0000-4000-8000-0000000000ad");

  public TestAuthHandler(
      IOptionsMonitor<AuthenticationSchemeOptions> options,
      ILoggerFactory logger,
      UrlEncoder encoder) : base(options, logger, encoder)
  {
  }

  protected override Task<AuthenticateResult> HandleAuthenticateAsync()
  {
    if (Request.Headers.ContainsKey(AnonymousHeader))
      return Task.FromResult(AuthenticateResult.NoResult());

    var sub = Request.Headers.TryGetValue(SubHeader, out var s) ? s.ToString() : DefaultAdminId.ToString();
    var roles = Request.Headers.TryGetValue(RolesHeader, out var r) ? r.ToString() : "Admin";

    var claims = new List<Claim> { new("sub", sub), new("name", "Test User") };
    foreach (var role in roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      if (role != "none") claims.Add(new Claim("role", role));

    var identity = new ClaimsIdentity(claims, "Test", nameType: "name", roleType: "role");
    return Task.FromResult(AuthenticateResult.Success(
      new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
  }
}
