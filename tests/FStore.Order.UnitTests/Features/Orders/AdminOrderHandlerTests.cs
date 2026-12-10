using AwesomeAssertions;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Order.Application.Features.Orders.Commands.CancelOrder;
using FStore.Order.Application.Features.Orders.Commands.DeliverOrder;
using FStore.Order.Application.Features.Orders.Commands.ShipOrder;
using FStore.Order.Application.Features.Orders.Queries.GetOrders;
using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using FStore.Order.UnitTests.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Order.UnitTests.Features.Orders;

public class AdminOrderHandlerTests
{
  private static async Task<OrderEntity> Seed(OrderDbContext db, OrderStatus target, DateTime? createdAt = null)
  {
    var order = new OrderEntity { UserId = Guid.NewGuid(), ShippingAddress = "1 Main St" };
    if (createdAt is not null) order.CreatedAt = createdAt.Value;
    order.AddItem(Guid.NewGuid(), "Shoe", 50m, 2);

    switch (target)
    {
      case OrderStatus.StockReserved: order.MarkAsStockReserved(); break;
      case OrderStatus.Paid: order.MarkAsStockReserved(); order.MarkAsPaid(); break;
      case OrderStatus.Shipped: order.MarkAsStockReserved(); order.MarkAsPaid(); order.MarkAsShipped(); break;
      case OrderStatus.Delivered: order.MarkAsStockReserved(); order.MarkAsPaid(); order.MarkAsShipped(); order.MarkAsDelivered(); break;
      case OrderStatus.Cancelled: order.MarkAsCancelled("because"); break;
    }

    db.Orders.Add(order);
    await db.SaveChangesAsync();
    return order;
  }

  private static ShipOrderCommandHandler ShipHandler(OrderDbContext db, IEventBus bus)
    => new(db, bus, NullLogger<ShipOrderCommandHandler>.Instance);

  private static DeliverOrderCommandHandler DeliverHandler(OrderDbContext db, IEventBus bus)
    => new(db, bus, NullLogger<DeliverOrderCommandHandler>.Instance);

  [Fact]
  public async Task ShipMovesAPaidOrderToShippedAndPublishesOneEvent()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Paid);
    var bus = Substitute.For<IEventBus>();

    var dto = await ShipHandler(db, bus).Handle(new ShipOrderCommand(order.Id), CancellationToken.None);

    dto.Status.Should().Be("Shipped");
    dto.UpdatedAt.Should().NotBeNull();
    await bus.Received(1).PublishAsync(
      Arg.Is<OrderShippedEvent>(e => e.OrderId == order.Id && e.UserId == order.UserId),
      Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task ShipAcceptsTheLegacyConfirmedStatus()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Pending);
    typeof(OrderEntity).GetProperty(nameof(OrderEntity.Status))!.SetValue(order, OrderStatus.Confirmed);
    await db.SaveChangesAsync();

    var dto = await ShipHandler(db, Substitute.For<IEventBus>())
      .Handle(new ShipOrderCommand(order.Id), CancellationToken.None);

    dto.Status.Should().Be("Shipped");
  }

  [Theory]
  [InlineData(OrderStatus.Pending)]
  [InlineData(OrderStatus.StockReserved)]
  [InlineData(OrderStatus.Shipped)]
  [InlineData(OrderStatus.Delivered)]
  [InlineData(OrderStatus.Cancelled)]
  public async Task ShipFromAnyOtherStatusIsAConflictAndPublishesNothing(OrderStatus status)
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, status);
    var bus = Substitute.For<IEventBus>();

    var act = () => ShipHandler(db, bus).Handle(new ShipOrderCommand(order.Id), CancellationToken.None);

    (await act.Should().ThrowAsync<ConflictException>()).WithMessage($"*{status}*");
    await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderShippedEvent>(), Arg.Any<CancellationToken>());
    db.Entry(order).Reload();
    order.Status.Should().Be(status);
  }

  [Fact]
  public async Task ShipTwiceIsAConflictTheSecondTime()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Paid);
    var bus = Substitute.For<IEventBus>();
    var handler = ShipHandler(db, bus);

    await handler.Handle(new ShipOrderCommand(order.Id), CancellationToken.None);
    var act = () => handler.Handle(new ShipOrderCommand(order.Id), CancellationToken.None);

    await act.Should().ThrowAsync<ConflictException>();
    await bus.Received(1).PublishAsync(Arg.Any<OrderShippedEvent>(), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task ShipAndDeliverOfAMissingOrderAreNotFound()
  {
    using var db = InMemoryDbContextFactory.Create();
    var bus = Substitute.For<IEventBus>();

    await ((Func<Task>)(() => ShipHandler(db, bus).Handle(new ShipOrderCommand(Guid.NewGuid()), default)))
      .Should().ThrowAsync<NotFoundException>();
    await ((Func<Task>)(() => DeliverHandler(db, bus).Handle(new DeliverOrderCommand(Guid.NewGuid()), default)))
      .Should().ThrowAsync<NotFoundException>();
  }

  [Fact]
  public async Task DeliverMovesAShippedOrderAndPublishesOneEvent()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Shipped);
    var bus = Substitute.For<IEventBus>();

    var dto = await DeliverHandler(db, bus).Handle(new DeliverOrderCommand(order.Id), CancellationToken.None);

    dto.Status.Should().Be("Delivered");
    await bus.Received(1).PublishAsync(
      Arg.Is<OrderDeliveredEvent>(e => e.OrderId == order.Id), Arg.Any<CancellationToken>());
  }

  [Theory]
  [InlineData(OrderStatus.Pending)]
  [InlineData(OrderStatus.StockReserved)]
  [InlineData(OrderStatus.Paid)]
  [InlineData(OrderStatus.Delivered)]
  [InlineData(OrderStatus.Cancelled)]
  public async Task DeliverFromAnyOtherStatusIsAConflict(OrderStatus status)
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, status);
    var bus = Substitute.For<IEventBus>();

    var act = () => DeliverHandler(db, bus).Handle(new DeliverOrderCommand(order.Id), CancellationToken.None);

    await act.Should().ThrowAsync<ConflictException>();
    await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderDeliveredEvent>(), Arg.Any<CancellationToken>());
  }

  [Theory]
  [InlineData(OrderStatus.Shipped)]
  [InlineData(OrderStatus.Delivered)]
  public async Task AShippedOrDeliveredOrderCannotBeCancelled(OrderStatus status)
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, status);
    var bus = Substitute.For<IEventBus>();

    var act = () => new CancelOrderCommandHandler(db, bus)
      .Handle(new CancelOrderCommand(order.Id, "late"), CancellationToken.None);

    await act.Should().ThrowAsync<ConflictException>();
    await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderCancelledEvent>(), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task GetOrdersFiltersByStatusAndPagesStably()
  {
    using var db = InMemoryDbContextFactory.Create();
    var same = DateTime.UtcNow.AddHours(-1);
    for (var i = 0; i < 5; i++) await Seed(db, OrderStatus.Paid, same);
    await Seed(db, OrderStatus.Shipped);
    await Seed(db, OrderStatus.Cancelled);
    var handler = new GetOrdersQueryHandler(db);

    var paid = await handler.Handle(new GetOrdersQuery(OrderStatus.Paid, 1, 2), default);
    paid.TotalCount.Should().Be(5);
    paid.Items.Should().HaveCount(2).And.OnlyContain(o => o.Status == "Paid" && o.ItemCount == 2);

    var seen = new List<Guid>();
    for (var page = 1; page <= 3; page++)
      seen.AddRange((await handler.Handle(new GetOrdersQuery(OrderStatus.Paid, page, 2), default)).Items.Select(o => o.Id));
    seen.Should().OnlyHaveUniqueItems().And.HaveCount(5);

    (await handler.Handle(new GetOrdersQuery(), default)).TotalCount.Should().Be(7);
  }

  [Fact]
  public async Task GetOrdersListsNewestFirstAndPaidFilterIncludesLegacyConfirmed()
  {
    using var db = InMemoryDbContextFactory.Create();
    var old = await Seed(db, OrderStatus.Paid, DateTime.UtcNow.AddDays(-2));
    var recent = await Seed(db, OrderStatus.Paid, DateTime.UtcNow.AddDays(-1));
    var legacy = await Seed(db, OrderStatus.Pending, DateTime.UtcNow.AddDays(-3));
    typeof(OrderEntity).GetProperty(nameof(OrderEntity.Status))!.SetValue(legacy, OrderStatus.Confirmed);
    await db.SaveChangesAsync();

    var result = await new GetOrdersQueryHandler(db).Handle(new GetOrdersQuery(OrderStatus.Paid), default);

    result.Items.Select(o => o.Id).Should().Equal(recent.Id, old.Id, legacy.Id);
  }

  [Fact]
  public async Task GetOrdersCapsThePageSizeAtFifty()
  {
    using var db = InMemoryDbContextFactory.Create();
    for (var i = 0; i < 55; i++) await Seed(db, OrderStatus.Paid);

    var result = await new GetOrdersQueryHandler(db).Handle(new GetOrdersQuery(null, 1, 500), default);

    result.PageSize.Should().Be(50);
    result.Items.Should().HaveCount(50);
    result.TotalCount.Should().Be(55);
  }

  [Fact]
  public async Task GetOrdersReturnsEmptyPageWhenLargePageOffsetExceedsTotal()
  {
    using var db = InMemoryDbContextFactory.Create();
    await Seed(db, OrderStatus.Paid);

    var result = await new GetOrdersQueryHandler(db)
      .Handle(new GetOrdersQuery(null, int.MaxValue, 2), default);

    result.Items.Should().BeEmpty();
    result.TotalCount.Should().Be(1);
    result.PageNumber.Should().Be(int.MaxValue);
    result.PageSize.Should().Be(2);
  }

  [Fact]
  public void GetOrdersValidatorRejectsAnUnknownStatusAndBadPaging()
  {
    var validator = new GetOrdersQueryValidator();
    validator.Validate(new GetOrdersQuery((OrderStatus)99)).IsValid.Should().BeFalse();
    validator.Validate(new GetOrdersQuery(null, 0, 10)).IsValid.Should().BeFalse();
    validator.Validate(new GetOrdersQuery(null, 1, 0)).IsValid.Should().BeFalse();
    validator.Validate(new GetOrdersQuery(OrderStatus.Paid, 1, 10)).IsValid.Should().BeTrue();
  }
}
