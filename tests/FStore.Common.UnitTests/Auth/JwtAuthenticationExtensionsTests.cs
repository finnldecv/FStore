using AwesomeAssertions;
using FStore.Common.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FStore.Common.UnitTests.Auth;

public class JwtAuthenticationExtensionsTests
{
  private const string ValidKey = "dGVzdC1vbmx5LWtleS1mb3ItY29tbW9uLXVuaXQtdGVzdHMhIQ=="; // > 32 bytes

  private static ServiceProvider Build(Dictionary<string, string?> values)
  {
    var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddFStoreJwtAuth(config);
    return services.BuildServiceProvider();
  }

  private static Dictionary<string, string?> Settings(string? key = ValidKey, string? issuer = "iss", string? audience = "aud", string? minutes = "15") => new()
  {
    ["Jwt:SigningKeyBase64"] = key,
    ["Jwt:Issuer"] = issuer,
    ["Jwt:Audience"] = audience,
    ["Jwt:AccessTokenMinutes"] = minutes
  };

  [Fact]
  public void ValidConfigurationBuildsOptions()
  {
    using var sp = Build(Settings());

    var options = sp.GetRequiredService<IOptions<JwtOptions>>().Value;

    options.Issuer.Should().Be("iss");
    options.SigningKeyBase64.Should().Be(ValidKey);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("not base64 !!")]
  [InlineData("c2hvcnQ=")] // valid Base64, but only 5 bytes
  public void InvalidKeyFailsValidation(string? key)
  {
    using var sp = Build(Settings(key: key));

    var act = () => sp.GetRequiredService<IOptions<JwtOptions>>().Value;

    act.Should().Throw<OptionsValidationException>().WithMessage("*SigningKeyBase64*");
  }

  [Fact]
  public void MissingIssuerFailsValidation()
  {
    using var sp = Build(Settings(issuer: ""));

    var act = () => sp.GetRequiredService<IOptions<JwtOptions>>().Value;

    act.Should().Throw<OptionsValidationException>().WithMessage("*Issuer*");
  }

  [Fact]
  public void NonPositiveLifetimeFailsValidation()
  {
    using var sp = Build(Settings(minutes: "0"));

    var act = () => sp.GetRequiredService<IOptions<JwtOptions>>().Value;

    act.Should().Throw<OptionsValidationException>().WithMessage("*AccessTokenMinutes*");
  }

  [Theory]
  [InlineData(AuthPolicies.Authenticated)]
  [InlineData(AuthPolicies.AdminOnly)]
  [InlineData(AuthPolicies.CustomerOrAdmin)]
  public async Task PoliciesAreRegistered(string policy)
  {
    using var sp = Build(Settings());

    var found = await sp.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync(policy);

    found.Should().NotBeNull();
  }

  [Fact]
  public void CurrentUserIsRegistered()
  {
    using var sp = Build(Settings());

    sp.CreateScope().ServiceProvider.GetService<ICurrentUser>().Should().BeOfType<HttpContextCurrentUser>();
  }
}
