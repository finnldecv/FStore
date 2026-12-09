using System.Net;
using AwesomeAssertions;

namespace FStore.ApiGateway.IntegrationTests;

// Its own class (and so its own gateway instance): the rate-limit buckets live in the running app.
public class RateLimitTests : IClassFixture<GatewayFactory>
{
  private readonly GatewayFactory _factory;

  public RateLimitTests(GatewayFactory factory) => _factory = factory;

  [Fact]
  public async Task Login_AboveTheLimit_Is429WithRetryAfter()
  {
    var client = _factory.CreateClient();

    for (var i = 0; i < GatewayFactory.AuthPerMinute; i++)
    {
      using var ok = await client.PostAsync("/identity/api/auth/login", null);
      ok.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    using var limited = await client.PostAsync("/identity/api/auth/login", null);

    limited.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    limited.Headers.Contains("Retry-After").Should().BeTrue();
  }

  [Fact]
  public async Task OtherRoutes_AreNotAffectedByTheAuthLimit()
  {
    var client = _factory.CreateClient();

    for (var i = 0; i < GatewayFactory.AuthPerMinute + 2; i++)
    {
      using var response = await client.GetAsync("/catalog/api/products");
      response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
  }
}
