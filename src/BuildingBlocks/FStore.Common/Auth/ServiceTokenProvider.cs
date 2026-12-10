using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FStore.Common.Auth;

/// <summary>Creates short-lived tokens that one service uses to call another service's internal endpoints.</summary>
public interface IServiceTokenProvider
{
  /// <summary>A signed token with the <see cref="AuthPolicies.ServiceRole"/> role, valid for two minutes.</summary>
  string CreateToken(string serviceName);
}

/// <summary>
/// Signs with the shared JWT key, so no new secret exists. Users can never get the Service role: Identity
/// only issues the roles stored in its database (Customer, Admin) and never reads a role from a request.
/// </summary>
public sealed class ServiceTokenProvider : IServiceTokenProvider
{
  private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

  private readonly JwtOptions _options;

  public ServiceTokenProvider(IOptions<JwtOptions> options) => _options = options.Value;

  public string CreateToken(string serviceName)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

    var now = DateTime.UtcNow;
    var claims = new List<Claim>
    {
      new(JwtRegisteredClaimNames.Sub, $"service:{serviceName}"),
      new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
      new("name", serviceName),
      new("role", AuthPolicies.ServiceRole)
    };

    var key = new SymmetricSecurityKey(Convert.FromBase64String(_options.SigningKeyBase64));
    var token = new JwtSecurityToken(
      _options.Issuer,
      _options.Audience,
      claims,
      notBefore: now.AddSeconds(-30),
      expires: now.Add(Lifetime),
      signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

    return new JwtSecurityTokenHandler().WriteToken(token);
  }
}
