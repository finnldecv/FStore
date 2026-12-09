using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace FStore.Basket.IntegrationTests.Auth;

/// <summary>Creates real signed JWTs so the tests exercise the actual authentication pipeline.</summary>
public static class TestTokens
{
  public const string SigningKeyBase64 = "dGVzdC1vbmx5LWtleS1mb3ItYmFza2V0LWludGVncmF0aW9uLXRlc3Rz";
  public const string Issuer = "FStore.Identity";
  public const string Audience = "FStore.Client";

  public static string Create(Guid userId, params string[] roles)
  {
    var claims = new List<Claim> { new("sub", userId.ToString()), new("name", "test") };
    claims.AddRange(roles.Select(r => new Claim("role", r)));

    var key = new SymmetricSecurityKey(Convert.FromBase64String(SigningKeyBase64));
    var token = new JwtSecurityToken(
      Issuer, Audience, claims,
      notBefore: DateTime.UtcNow.AddMinutes(-1),
      expires: DateTime.UtcNow.AddMinutes(15),
      signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

    return new JwtSecurityTokenHandler().WriteToken(token);
  }
}
