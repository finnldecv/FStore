using System.IdentityModel.Tokens.Jwt;
using AwesomeAssertions;
using FStore.Common.Auth;
using Opt = Microsoft.Extensions.Options.Options;
using Microsoft.IdentityModel.Tokens;

namespace FStore.Common.UnitTests.Auth;

public class ServiceTokenProviderTests
{
  private static readonly JwtOptions Options = new()
  {
    Issuer = "FStore.Identity",
    Audience = "FStore.Client",
    SigningKeyBase64 = Convert.ToBase64String(new byte[32].Select((_, i) => (byte)(i + 1)).ToArray())
  };

  [Fact]
  public void TheTokenIsSignedWithTheSharedKeyAndCarriesOnlyTheServiceRole()
  {
    var token = new ServiceTokenProvider(Opt.Create(Options)).CreateToken("order-api");

    var principal = new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(token, new TokenValidationParameters
    {
      ValidIssuer = Options.Issuer,
      ValidAudience = Options.Audience,
      IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(Options.SigningKeyBase64)),
      RoleClaimType = "role",
      NameClaimType = "name"
    }, out var validated);

    principal.IsInRole(AuthPolicies.ServiceRole).Should().BeTrue();
    principal.IsInRole(AuthPolicies.AdminRole).Should().BeFalse();
    principal.FindFirst("sub")!.Value.Should().Be("service:order-api");
    (validated.ValidTo - DateTime.UtcNow).Should().BeLessThan(TimeSpan.FromMinutes(3));
  }

  [Fact]
  public void ABlankServiceNameIsRejected()
  {
    var provider = new ServiceTokenProvider(Opt.Create(Options));
    var act = () => provider.CreateToken(" ");
    act.Should().Throw<ArgumentException>();
  }
}
