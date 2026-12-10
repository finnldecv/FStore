using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using FStore.Common.Models;
using FStore.Order.Application.Features.Orders.DTOs;
using FStore.Order.Domain.Entities;
using FStore.Order.Infrastructure.Data;
using FStore.Order.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Order.IntegrationTests.Controllers;

public class AdminOrdersControllerTests : IClassFixture<OrderApiFactory>, IAsyncLifetime
{
  private readonly OrderApiFactory _factory;

  public AdminOrdersControllerTests(OrderApiFactory factory) => _factory = factory;

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  private async Task<Guid> Seed(Guid userId, Action<OrderEntity>? advance = null)
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    var order = new OrderEntity { UserId = userId, ShippingAddress = "1 Main St" };
    order.AddItem(Guid.NewGuid(), "Shoe", 40m, 2);
    advance?.Invoke(order);
    db.Orders.Add(order);
    await db.SaveChangesAsync();
    return order.Id;
  }

  private static void ToPaid(OrderEntity o) { o.MarkAsStockReserved(); o.MarkAsPaid(); }

  [Fact]
  public async Task CustomersGetForbiddenAndAnonymousGetUnauthorizedOnTheAdminEndpoints()
  {
    var userId = Guid.NewGuid();
    var id = await Seed(userId, ToPaid);
    var customer = _factory.CreateClientFor(userId, "Customer");
    var anonymous = _factory.CreateClient();

    (await customer.GetAsync("/api/orders")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await customer.PostAsync($"/api/orders/{id}/ship", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await customer.PostAsync($"/api/orders/{id}/deliver", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await anonymous.GetAsync("/api/orders")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await anonymous.PostAsync($"/api/orders/{id}/ship", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await anonymous.PostAsync($"/api/orders/{id}/deliver", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task AdminListsOrdersWithAFilterAndPaging()
  {
    for (var i = 0; i < 3; i++) await Seed(Guid.NewGuid(), ToPaid);
    await Seed(Guid.NewGuid());
    var admin = _factory.CreateClientFor(Guid.NewGuid(), "Admin");

    var all = await admin.GetFromJsonAsync<PagedResult<OrderSummaryDto>>("/api/orders");
    all!.TotalCount.Should().Be(4);

    var paid = await admin.GetFromJsonAsync<PagedResult<OrderSummaryDto>>("/api/orders?status=Paid&page=2&pageSize=2");
    paid!.TotalCount.Should().Be(3);
    paid.Items.Should().HaveCount(1).And.OnlyContain(o => o.Status == "Paid" && o.ItemCount == 2);

    (await admin.GetAsync("/api/orders?status=Nonsense")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await admin.GetAsync("/api/orders?page=0")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task AdminShipsThenDeliversAndRepeatsAreConflicts()
  {
    var userId = Guid.NewGuid();
    var id = await Seed(userId, ToPaid);
    var admin = _factory.CreateClientFor(Guid.NewGuid(), "Admin");

    (await admin.PostAsync($"/api/orders/{id}/deliver", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

    var shipped = await admin.PostAsync($"/api/orders/{id}/ship", null);
    shipped.StatusCode.Should().Be(HttpStatusCode.OK);
    (await shipped.Content.ReadFromJsonAsync<OrderDto>())!.Status.Should().Be("Shipped");
    (await admin.PostAsync($"/api/orders/{id}/ship", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

    var delivered = await admin.PostAsync($"/api/orders/{id}/deliver", null);
    delivered.StatusCode.Should().Be(HttpStatusCode.OK);
    var dto = (await delivered.Content.ReadFromJsonAsync<OrderDto>())!;
    dto.Status.Should().Be("Delivered");
    dto.UpdatedAt.Should().NotBeNull();
    (await admin.PostAsync($"/api/orders/{id}/deliver", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);


    // The owner sees the new status.
    var owner = _factory.CreateClientFor(userId, "Customer");
    (await owner.GetFromJsonAsync<OrderDto>($"/api/orders/{id}"))!.Status.Should().Be("Delivered");
  }

  [Fact]
  public async Task ConflictResponseIsAProblemDetailWithTheCurrentStatus()
  {
    var id = await Seed(Guid.NewGuid());
    var admin = _factory.CreateClientFor(Guid.NewGuid(), "Admin");

    var response = await admin.PostAsync($"/api/orders/{id}/ship", null);

    response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    (await response.Content.ReadAsStringAsync()).Should().Contain("Pending");
  }

  [Fact]
  public async Task ShippingAMissingOrderIs404()
  {
    var admin = _factory.CreateClientFor(Guid.NewGuid(), "Admin");
    (await admin.PostAsync($"/api/orders/{Guid.NewGuid()}/ship", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task TwoAdminsShippingAtOnceGetOneSuccessAndOneConflict()
  {
    var id = await Seed(Guid.NewGuid(), ToPaid);
    var a = _factory.CreateClientFor(Guid.NewGuid(), "Admin");
    var b = _factory.CreateClientFor(Guid.NewGuid(), "Admin");
    using var gate = _factory.ShipSaveBarrier.ArmForTwoSaves();

    var responsesTask = Task.WhenAll(
      a.PostAsync($"/api/orders/{id}/ship", null), b.PostAsync($"/api/orders/{id}/ship", null));
    var bothHandlersReachedSave = true;
    try
    {
      await gate.BothArrived.WaitAsync(TimeSpan.FromSeconds(30));
    }
    catch (TimeoutException)
    {
      bothHandlersReachedSave = false;
    }
    finally
    {
      gate.Release();
    }

    var responses = await responsesTask.WaitAsync(TimeSpan.FromSeconds(30));

    bothHandlersReachedSave.Should().BeTrue("both handlers must load Paid before either saves");
    responses.Select(r => r.StatusCode).Should()
      .BeEquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
  }

  [Fact]
  public async Task CancellingAShippedOrderIsAConflict()
  {
    var userId = Guid.NewGuid();
    var id = await Seed(userId, o => { ToPaid(o); o.MarkAsShipped(); });
    var owner = _factory.CreateClientFor(userId, "Customer");

    var response = await owner.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/orders/{id}")
    {
      Content = JsonContent.Create(new { reason = "late" })
    });

    response.StatusCode.Should().Be(HttpStatusCode.Conflict);
  }

  [Fact]
  public async Task CancelledOrdersExposeTheirReasonAndMineStillReturnsOnlyTheCallersOrders()
  {
    var userId = Guid.NewGuid();
    var id = await Seed(userId, o => o.MarkAsCancelled("payment declined"));
    await Seed(Guid.NewGuid());
    var owner = _factory.CreateClientFor(userId, "Customer");

    var order = await owner.GetFromJsonAsync<OrderDto>($"/api/orders/{id}");
    order!.CancellationReason.Should().Be("payment declined");

    var mine = await owner.GetFromJsonAsync<List<OrderDto>>("/api/orders/mine");
    mine.Should().ContainSingle().Which.CancellationReason.Should().Be("payment declined");
  }
}
