using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace FStore.ApiGateway.IntegrationTests;

/// <summary>
/// Runs the real gateway (routes, JWT validation, policies, rate limiter) in memory. Every route's cluster points at
/// one stub backend that answers 200, so a 200 means "the gateway let the request through".
/// </summary>
public class GatewayFactory : WebApplicationFactory<Program>
{
  public const string SigningKeyBase64 = "dGVzdC1vbmx5LWtleS1mb3ItZ2F0ZXdheS1pbnRlZ3JhdGlvbi10ZXN0cw==";
  public const string Issuer = "FStore.Identity";
  public const string Audience = "FStore.Client";
  public const int AuthPerMinute = 3;
  public const string AllowedOrigin = "https://app.example.com";

  private readonly WebApplication _backend;

  public GatewayFactory()
  {
    var builder = WebApplication.CreateBuilder();
    builder.Logging.ClearProviders();
    _backend = builder.Build();
    _backend.MapFallback(() => Results.Ok("backend"));
    _backend.Urls.Add("http://127.0.0.1:0");
    _backend.Start();
  }

  private string BackendAddress => _backend.Urls.First();

  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    builder.UseEnvironment("Testing");
    builder.ConfigureAppConfiguration((_, config) =>
    {
      var settings = new Dictionary<string, string?>
      {
        ["Jwt:SigningKeyBase64"] = SigningKeyBase64,
        ["Jwt:Issuer"] = Issuer,
        ["Jwt:Audience"] = Audience,
        ["Cors:AllowedOrigins"] = AllowedOrigin,
        ["RateLimiting:AuthPerMinute"] = AuthPerMinute.ToString(),
        ["RateLimiting:RefreshPerMinute"] = "1000",
        ["RateLimiting:GlobalPerMinute"] = "1000"
      };
      foreach (var (cluster, destination) in new[]
      {
        ("catalog-cluster", "catalog-api"), ("basket-cluster", "basket-api"),
        ("order-cluster", "order-api"), ("identity-cluster", "identity-api")
      })
      {
        settings[$"ReverseProxy:Clusters:{cluster}:Destinations:{destination}:Address"] = BackendAddress;
      }
      config.AddInMemoryCollection(settings);
    });
    builder.ConfigureLogging(logging => logging.ClearProviders());
  }

  protected override void Dispose(bool disposing)
  {
    base.Dispose(disposing);
    if (disposing) _backend.StopAsync().GetAwaiter().GetResult();
  }

  public static string CreateToken(params string[] roles)
  {
    var claims = new List<Claim> { new("sub", Guid.NewGuid().ToString()), new("name", "test") };
    foreach (var role in roles) claims.Add(new Claim("role", role));

    var key = new SymmetricSecurityKey(Convert.FromBase64String(SigningKeyBase64));
    var token = new JwtSecurityToken(
      Issuer, Audience, claims,
      notBefore: DateTime.UtcNow.AddMinutes(-1),
      expires: DateTime.UtcNow.AddMinutes(15),
      signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    return new JwtSecurityTokenHandler().WriteToken(token);
  }
}
