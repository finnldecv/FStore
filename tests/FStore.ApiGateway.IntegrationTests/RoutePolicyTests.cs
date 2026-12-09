using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;

namespace FStore.ApiGateway.IntegrationTests;

public class RoutePolicyTests : IClassFixture<GatewayFactory>
{
  private readonly GatewayFactory _factory;

  public RoutePolicyTests(GatewayFactory factory) => _factory = factory;

  private async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, string? token = null)
  {
    var client = _factory.CreateClient();
    using var request = new HttpRequestMessage(method, path);
    if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    using var response = await client.SendAsync(request);
    return response.StatusCode;
  }

  [Fact]
  public async Task CatalogRead_IsAnonymous() =>
    (await SendAsync(HttpMethod.Get, "/catalog/api/products")).Should().Be(HttpStatusCode.OK);

  [Fact]
  public async Task CatalogWrite_WithoutToken_Is401() =>
    (await SendAsync(HttpMethod.Post, "/catalog/api/products")).Should().Be(HttpStatusCode.Unauthorized);

  [Fact]
  public async Task CatalogWrite_AsCustomer_Is403() =>
    (await SendAsync(HttpMethod.Post, "/catalog/api/products", GatewayFactory.CreateToken("Customer")))
      .Should().Be(HttpStatusCode.Forbidden);

  [Fact]
  public async Task CatalogWrite_AsAdmin_PassesThrough() =>
    (await SendAsync(HttpMethod.Post, "/catalog/api/products", GatewayFactory.CreateToken("Admin")))
      .Should().Be(HttpStatusCode.OK);

  [Theory]
  [InlineData("/basket/api/basket")]
  [InlineData("/order/api/orders/mine")]
  public async Task BasketAndOrder_WithoutToken_Are401(string path) =>
    (await SendAsync(HttpMethod.Get, path)).Should().Be(HttpStatusCode.Unauthorized);

  [Theory]
  [InlineData("/basket/api/basket")]
  [InlineData("/order/api/orders/mine")]
  public async Task BasketAndOrder_WithToken_PassThrough(string path) =>
    (await SendAsync(HttpMethod.Get, path, GatewayFactory.CreateToken("Customer"))).Should().Be(HttpStatusCode.OK);

  [Fact]
  public async Task Identity_Login_IsAnonymous() =>
    (await SendAsync(HttpMethod.Post, "/identity/api/auth/login")).Should().Be(HttpStatusCode.OK);

  [Fact]
  public async Task TokenSignedWithAnotherKey_Is401()
  {
    var forged = GatewayFactory.CreateToken("Admin");
    forged = forged[..^4] + (forged.EndsWith("AAAA") ? "BBBB" : "AAAA");
    (await SendAsync(HttpMethod.Post, "/catalog/api/products", forged)).Should().Be(HttpStatusCode.Unauthorized);
  }
}
