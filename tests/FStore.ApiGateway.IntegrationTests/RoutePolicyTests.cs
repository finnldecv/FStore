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

  private const string ProductId = "3f2b8c1e-0000-4000-8000-000000000001";

  [Theory]
  [InlineData("POST", "/catalog/api/products")]
  [InlineData("PUT", "/catalog/api/products/" + ProductId)]
  [InlineData("DELETE", "/catalog/api/products/" + ProductId)]
  [InlineData("PUT", "/catalog/api/products/" + ProductId + "/owner")]
  public async Task CatalogProductWrites_AreVendorOrAdmin(string method, string path)
  {
    var http = new HttpMethod(method);

    (await SendAsync(http, path)).Should().Be(HttpStatusCode.Unauthorized);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Customer"))).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken())).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Vendor"))).Should().Be(HttpStatusCode.OK);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Customer", "Vendor"))).Should().Be(HttpStatusCode.OK);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Admin"))).Should().Be(HttpStatusCode.OK);
  }

  [Theory]
  [InlineData("POST", "/catalog/api/categories")]
  [InlineData("PUT", "/catalog/api/categories/" + ProductId)]
  [InlineData("DELETE", "/catalog/api/categories/" + ProductId)]
  public async Task CatalogCategoryWrites_StayAdminOnly(string method, string path)
  {
    var http = new HttpMethod(method);

    (await SendAsync(http, path)).Should().Be(HttpStatusCode.Unauthorized);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Customer"))).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Vendor"))).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Customer", "Vendor"))).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Admin"))).Should().Be(HttpStatusCode.OK);
  }

  [Theory]
  [InlineData("/catalog/api/products")]
  [InlineData("/catalog/api/products/mine")]
  [InlineData("/catalog/api/products/" + ProductId)]
  [InlineData("/catalog/api/categories")]
  public async Task CatalogReads_StayAnonymousAtTheGateway(string path) =>
    // The service decides who may call `mine` (401 without a token, 403 for a Customer).
    (await SendAsync(HttpMethod.Get, path)).Should().Be(HttpStatusCode.OK);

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

  [Theory]
  [InlineData("GET", "/identity/api/users")]
  [InlineData("GET", "/identity/api/users?search=bob&page=2")]
  [InlineData("GET", "/identity/api/users/3f2b8c1e-0000-4000-8000-000000000001")]
  [InlineData("PUT", "/identity/api/users/3f2b8c1e-0000-4000-8000-000000000001/roles")]
  [InlineData("POST", "/identity/api/users/3f2b8c1e-0000-4000-8000-000000000001/lock")]
  [InlineData("POST", "/identity/api/users/3f2b8c1e-0000-4000-8000-000000000001/unlock")]
  public async Task IdentityUsers_AreAdminOnly(string method, string path)
  {
    var http = new HttpMethod(method);

    (await SendAsync(http, path)).Should().Be(HttpStatusCode.Unauthorized);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Customer"))).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Vendor"))).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken())).Should().Be(HttpStatusCode.Forbidden);
    (await SendAsync(http, path, GatewayFactory.CreateToken("Admin"))).Should().Be(HttpStatusCode.OK);
  }

  [Theory]
  [InlineData("/identity/api/auth/register")]
  [InlineData("/identity/api/auth/refresh")]
  [InlineData("/identity/api/auth/logout")]
  public async Task IdentityAuth_StaysAnonymous(string path) =>
    (await SendAsync(HttpMethod.Post, path)).Should().Be(HttpStatusCode.OK);

  [Fact]
  public async Task IdentityUsersLookalikes_AreNotCaughtByTheAdminRoute() =>
    // Only /api/users is admin-only; a path that merely starts with the same letters stays on the anonymous route.
    (await SendAsync(HttpMethod.Get, "/identity/api/usersx")).Should().Be(HttpStatusCode.OK);

  [Fact]
  public async Task TokenSignedWithAnotherKey_Is401()
  {
    var forged = GatewayFactory.CreateToken("Admin");
    forged = forged[..^4] + (forged.EndsWith("AAAA") ? "BBBB" : "AAAA");
    (await SendAsync(HttpMethod.Post, "/catalog/api/products", forged)).Should().Be(HttpStatusCode.Unauthorized);
  }
}
