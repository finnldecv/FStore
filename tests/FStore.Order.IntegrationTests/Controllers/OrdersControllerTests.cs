using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using FStore.Order.Application.Features.Orders.DTOs;
using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using FStore.Order.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Order.IntegrationTests.Controllers;

public class OrdersControllerTests : IClassFixture<OrderApiFactory>, IAsyncLifetime
{
  private readonly OrderApiFactory _factory;

  public OrdersControllerTests(OrderApiFactory factory)
  {
    _factory = factory;
  }

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  /// <summary>Orders only come from the saga, so tests seed them straight into the database.</summary>
  private async Task<OrderDto> Create(HttpClient client, Guid userId)
  {
    using (var scope = _factory.Services.CreateScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
      var order = new OrderEntity { UserId = userId, ShippingAddress = "123 Main St" };
      order.AddItem(Guid.NewGuid(), "Laptop", 1499.99m, 1);
      db.Orders.Add(order);
      await db.SaveChangesAsync();
      var response = await client.GetAsync($"/api/orders/{order.Id}");
      response.StatusCode.Should().Be(HttpStatusCode.OK);
      return (await response.Content.ReadFromJsonAsync<OrderDto>())!;
    }
  }

  private static HttpRequestMessage CancelRequest(Guid id) => new()
  {
    Method = HttpMethod.Delete,
    RequestUri = new Uri($"/api/orders/{id}", UriKind.Relative),
    Content = JsonContent.Create(new { reason = "Changed mind" })
  };

  [Fact]
  public async Task WithoutATokenEveryEndpointIsUnauthorized()
  {
    var client = _factory.CreateClient();

    (await client.GetAsync("/api/orders/mine")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await client.GetAsync($"/api/orders/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await client.SendAsync(CancelRequest(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task GetMineWithNoOrdersReturnsEmptyList()
  {
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var response = await client.GetAsync("/api/orders/mine");

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var orders = await response.Content.ReadFromJsonAsync<List<OrderDto>>();
    orders.Should().NotBeNull().And.BeEmpty();
  }

  [Fact]
  public async Task PostingAnOrderIsNotRoutableForACustomerOrAnAdmin()
  {
    var marker = $"price-hole-{Guid.NewGuid()}";
    var body = new
    {
      shippingAddress = marker,
      items = new[] { new { productId = Guid.NewGuid(), productName = "Laptop", unitPrice = 0.01m, quantity = 1 } }
    };

    foreach (var client in new[] { _factory.CreateClientFor(Guid.NewGuid()), _factory.CreateClientFor(Guid.NewGuid(), "Admin") })
    {
      var response = await client.PostAsJsonAsync("/api/orders", body);
      response.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
    }

    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    (await db.Orders.CountAsync(o => o.ShippingAddress == marker)).Should().Be(0);
  }

  [Fact]
  public async Task AnOrderIsVisibleToItsTokenUser()
  {
    var userId = Guid.NewGuid();
    var client = _factory.CreateClientFor(userId);

    var created = await Create(client, userId);

    created.UserId.Should().Be(userId);
    created.Status.Should().Be("Pending");
  }

  [Fact]
  public async Task GetMineReturnsOnlyTheCallersOrders()
  {
    var aliceId = Guid.NewGuid();
    var bobId = Guid.NewGuid();
    var alice = _factory.CreateClientFor(aliceId);
    var bob = _factory.CreateClientFor(bobId);
    await Create(alice, aliceId);
    await Create(alice, aliceId);
    await Create(bob, bobId);

    var aliceOrders = await (await alice.GetAsync("/api/orders/mine")).Content.ReadFromJsonAsync<List<OrderDto>>();
    var bobOrders = await (await bob.GetAsync("/api/orders/mine")).Content.ReadFromJsonAsync<List<OrderDto>>();

    aliceOrders.Should().HaveCount(2);
    bobOrders.Should().HaveCount(1);
  }

  [Fact]
  public async Task AnotherUsersTokenGetsNotFoundForGetAndCancel()
  {
    var ownerId = Guid.NewGuid();
    var owner = _factory.CreateClientFor(ownerId);
    var intruder = _factory.CreateClientFor(Guid.NewGuid());
    var order = await Create(owner, ownerId);

    (await intruder.GetAsync($"/api/orders/{order.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await intruder.SendAsync(CancelRequest(order.Id))).StatusCode.Should().Be(HttpStatusCode.NotFound);

    var stillPending = await (await owner.GetAsync($"/api/orders/{order.Id}")).Content.ReadFromJsonAsync<OrderDto>();
    stillPending!.Status.Should().Be("Pending");
  }

  [Fact]
  public async Task AdminCanGetAndCancelAnyOrder()
  {
    var ownerId = Guid.NewGuid();
    var owner = _factory.CreateClientFor(ownerId);
    var admin = _factory.CreateClientFor(Guid.NewGuid(), "Admin");
    var order = await Create(owner, ownerId);

    (await admin.GetAsync($"/api/orders/{order.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    (await admin.SendAsync(CancelRequest(order.Id))).StatusCode.Should().Be(HttpStatusCode.NoContent);
  }

  [Fact]
  public async Task OwnerCanCancelTheirOrder()
  {
    var userId = Guid.NewGuid();
    var client = _factory.CreateClientFor(userId);
    var created = await Create(client, userId);

    var cancelResponse = await client.SendAsync(CancelRequest(created.Id));

    cancelResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
    var fetched = await (await client.GetAsync($"/api/orders/{created.Id}")).Content.ReadFromJsonAsync<OrderDto>();
    fetched!.Status.Should().Be("Cancelled");
  }

  [Fact]
  public async Task GetById_WithUnknownId_ReturnsNotFound()
  {
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var response = await client.GetAsync($"/api/orders/{Guid.NewGuid()}");

    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task StockReservedAndPaidStatusesRoundTripAsStoredInts()
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();

    var order = new OrderEntity { UserId = Guid.NewGuid(), ShippingAddress = "1 Main St" };
    order.AddItem(Guid.NewGuid(), "Laptop", 10m, 1);
    order.MarkAsStockReserved();
    db.Orders.Add(order);
    await db.SaveChangesAsync();

    var reserved = await db.Database
      .SqlQuery<int>($"SELECT [Status] AS [Value] FROM Orders WHERE Id = {order.Id}")
      .SingleAsync();
    reserved.Should().Be(5);

    order.MarkAsPaid();
    await db.SaveChangesAsync();

    var paid = await db.Database
      .SqlQuery<int>($"SELECT [Status] AS [Value] FROM Orders WHERE Id = {order.Id}")
      .SingleAsync();
    paid.Should().Be(6);

    db.ChangeTracker.Clear();
    var reloaded = await db.Orders.Include(o => o.Items).SingleAsync(o => o.Id == order.Id);
    reloaded.Status.Should().Be(OrderStatus.Paid);
    reloaded.Items.Should().HaveCount(1);
  }
}
