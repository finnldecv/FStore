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

  private static object NewOrder(string item = "Laptop", decimal price = 1499.99m, int quantity = 1) => new
  {
    shippingAddress = "123 Main St",
    notes = "Leave at door",
    items = new[] { new { productId = Guid.NewGuid(), productName = item, unitPrice = price, quantity } }
  };

  private static async Task<OrderDto> Create(HttpClient client, object? body = null)
  {
    var response = await client.PostAsJsonAsync("/api/orders", body ?? NewOrder());
    response.StatusCode.Should().Be(HttpStatusCode.Created);
    return (await response.Content.ReadFromJsonAsync<OrderDto>())!;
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
    (await client.PostAsJsonAsync("/api/orders", NewOrder())).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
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
  public async Task TheOrderIsCreatedForTheTokenUserNotForAnyBodyValue()
  {
    var userId = Guid.NewGuid();
    var client = _factory.CreateClientFor(userId);
    var forged = new
    {
      userId = Guid.NewGuid(), // ignored: there is no such field any more
      shippingAddress = "123 Main St",
      items = new[] { new { productId = Guid.NewGuid(), productName = "Laptop", unitPrice = 10m, quantity = 1 } }
    };

    var created = await Create(client, forged);

    created.UserId.Should().Be(userId);
    var fetched = await (await client.GetAsync($"/api/orders/{created.Id}")).Content.ReadFromJsonAsync<OrderDto>();
    fetched!.UserId.Should().Be(userId);
    fetched.Status.Should().Be("Pending");
  }

  [Fact]
  public async Task GetMineReturnsOnlyTheCallersOrders()
  {
    var alice = _factory.CreateClientFor(Guid.NewGuid());
    var bob = _factory.CreateClientFor(Guid.NewGuid());
    await Create(alice);
    await Create(alice);
    await Create(bob);

    var aliceOrders = await (await alice.GetAsync("/api/orders/mine")).Content.ReadFromJsonAsync<List<OrderDto>>();
    var bobOrders = await (await bob.GetAsync("/api/orders/mine")).Content.ReadFromJsonAsync<List<OrderDto>>();

    aliceOrders.Should().HaveCount(2);
    bobOrders.Should().HaveCount(1);
  }

  [Fact]
  public async Task AnotherUsersTokenGetsNotFoundForGetAndCancel()
  {
    var owner = _factory.CreateClientFor(Guid.NewGuid());
    var intruder = _factory.CreateClientFor(Guid.NewGuid());
    var order = await Create(owner);

    (await intruder.GetAsync($"/api/orders/{order.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await intruder.SendAsync(CancelRequest(order.Id))).StatusCode.Should().Be(HttpStatusCode.NotFound);

    var stillPending = await (await owner.GetAsync($"/api/orders/{order.Id}")).Content.ReadFromJsonAsync<OrderDto>();
    stillPending!.Status.Should().Be("Pending");
  }

  [Fact]
  public async Task AdminCanGetAndCancelAnyOrder()
  {
    var owner = _factory.CreateClientFor(Guid.NewGuid());
    var admin = _factory.CreateClientFor(Guid.NewGuid(), "Admin");
    var order = await Create(owner);

    (await admin.GetAsync($"/api/orders/{order.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    (await admin.SendAsync(CancelRequest(order.Id))).StatusCode.Should().Be(HttpStatusCode.NoContent);
  }

  [Fact]
  public async Task OwnerCanCancelTheirOrder()
  {
    var client = _factory.CreateClientFor(Guid.NewGuid());
    var created = await Create(client);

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
  public async Task Create_WithEmptyItems_ReturnsBadRequest()
  {
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var response = await client.PostAsJsonAsync("/api/orders",
      new { shippingAddress = "Address", items = Array.Empty<object>() });

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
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
