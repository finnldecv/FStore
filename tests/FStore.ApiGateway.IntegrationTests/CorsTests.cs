using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FStore.ApiGateway.IntegrationTests;

public class CorsTests : IClassFixture<GatewayFactory>
{
  private readonly GatewayFactory _factory;

  public CorsTests(GatewayFactory factory) => _factory = factory;

  private static HttpRequestMessage Get(string origin)
  {
    var request = new HttpRequestMessage(HttpMethod.Get, "/catalog/api/products");
    request.Headers.Add("Origin", origin);
    return request;
  }

  [Fact]
  public async Task AConfiguredOriginGetsCorsHeaders()
  {
    using var response = await _factory.CreateClient().SendAsync(Get(GatewayFactory.AllowedOrigin));

    response.Headers.GetValues("Access-Control-Allow-Origin").Should().ContainSingle().Which.Should().Be(GatewayFactory.AllowedOrigin);
    response.Headers.GetValues("Access-Control-Allow-Credentials").Should().ContainSingle().Which.Should().Be("true");
  }

  [Fact]
  public async Task AnotherOriginGetsNone()
  {
    using var response = await _factory.CreateClient().SendAsync(Get("https://evil.example"));

    response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
  }

  [Fact]
  public async Task APreflightFromAConfiguredOriginIsAnswered()
  {
    var request = new HttpRequestMessage(HttpMethod.Options, "/basket/api/basket");
    request.Headers.Add("Origin", GatewayFactory.AllowedOrigin);
    request.Headers.Add("Access-Control-Request-Method", "PUT");

    using var response = await _factory.CreateClient().SendAsync(request);

    response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    response.Headers.GetValues("Access-Control-Allow-Origin").Should().ContainSingle();
  }

  [Theory]
  [InlineData("Production", "", true)]
  [InlineData("Production", "https://app.example.com", false)]
  [InlineData("Production", "*", true)]
  [InlineData("Production", "https://app.example.com/", true)]
  [InlineData("Development", "", false)]
  public void StartupValidatesTheOriginList(string environment, string origins, bool fails)
  {
    using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment(environment);
      builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["Jwt:SigningKeyBase64"] = GatewayFactory.SigningKeyBase64,
        ["Jwt:Issuer"] = GatewayFactory.Issuer,
        ["Jwt:Audience"] = GatewayFactory.Audience,
        ["Cors:AllowedOrigins"] = origins
      }));
      builder.ConfigureLogging(logging => logging.ClearProviders());
    });

    var start = () => factory.CreateClient();

    if (fails) start.Should().Throw<OptionsValidationException>().WithMessage("*CORS_ALLOWED_ORIGINS*");
    else start.Should().NotThrow();
  }
}

public class CorsOptionsTests
{
  [Fact]
  public void SplitsOnCommasAndSpaces()
  {
    new CorsOptions { AllowedOrigins = "https://a.example.com, https://b.example.com http://localhost:5173" }
      .Origins.Should().Equal("https://a.example.com", "https://b.example.com", "http://localhost:5173");
  }

  [Theory]
  [InlineData("https://app.example.com", true)]
  [InlineData("http://localhost:5173", true)]
  [InlineData("*", false)]
  [InlineData("https://*.example.com", false)]
  [InlineData("https://app.example.com/", false)]
  [InlineData("https://app.example.com/path", false)]
  [InlineData("https://app.example.com?x=1", false)]
  [InlineData("ftp://app.example.com", false)]
  [InlineData("app.example.com", false)]
  [InlineData("https://user@app.example.com", false)]
  public void ValidatesOneOrigin(string origin, bool valid) =>
    CorsOptions.IsValidOrigin(origin).Should().Be(valid);
}
