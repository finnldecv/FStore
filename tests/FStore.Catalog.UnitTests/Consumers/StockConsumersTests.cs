using AwesomeAssertions;
using FStore.Catalog.Application.Consumers;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Infrastructure.Data;
using FStore.Catalog.UnitTests.TestHelpers;
using FStore.EventBus;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Catalog.UnitTests.Consumers;

public class StockConsumersTests
{
  private static ConsumeContext<T> Ctx<T>(T message) where T : class
  {
    var ctx = Substitute.For<ConsumeContext<T>>();
    ctx.Message.Returns(message);
    ctx.CancellationToken.Returns(CancellationToken.None);
    return ctx;
  }

  private static async Task<Product> SeedProductAsync(CatalogDbContext db, string name, int stock)
  {
    var product = new Product { Name = name, StockQuantity = stock, CategoryId = Guid.NewGuid() };
    db.Products.Add(product);
    await db.SaveChangesAsync();
    return product;
  }

  private static OrderCreatedEvent Order(Guid orderId, params (Guid ProductId, int Quantity)[] items) => new()
  {
    OrderId = orderId,
    UserId = Guid.NewGuid(),
    Items = items.Select(i => new OrderCreatedItem { ProductId = i.ProductId, Quantity = i.Quantity }).ToList()
  };

  private static OrderCreatedConsumer Created(CatalogDbContext db, IEventBus bus) =>
    new(db, bus, NullLogger<OrderCreatedConsumer>.Instance);

  private static OrderCancelledConsumer Cancelled(CatalogDbContext db) =>
    new(db, NullLogger<OrderCancelledConsumer>.Instance);

  [Fact]
  public async Task AllInStockDecrementsStockWritesReservationsAndPublishesStockReserved()
  {
    using var db = InMemoryDbContextFactory.Create();
    var a = await SeedProductAsync(db, "A", 5);
    var b = await SeedProductAsync(db, "B", 3);
    var orderId = Guid.NewGuid();
    var bus = Substitute.For<IEventBus>();

    await Created(db, bus).Consume(Ctx(Order(orderId, (a.Id, 2), (b.Id, 3))));

    (await db.Products.FindAsync(a.Id))!.StockQuantity.Should().Be(3);
    (await db.Products.FindAsync(b.Id))!.StockQuantity.Should().Be(0);
    var reservations = await db.StockReservations.Where(r => r.OrderId == orderId).ToListAsync();
    reservations.Should().HaveCount(2);
    reservations.Should().OnlyContain(r => r.Status == StockReservationStatus.Reserved);
    await bus.Received(1).PublishAsync(
      Arg.Is<StockReservedEvent>(e => e.OrderId == orderId), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task OneItemShortChangesNothingAndPublishesFailure()
  {
    using var db = InMemoryDbContextFactory.Create();
    var a = await SeedProductAsync(db, "Plenty", 5);
    var b = await SeedProductAsync(db, "Scarce", 1);
    var orderId = Guid.NewGuid();
    var bus = Substitute.For<IEventBus>();

    await Created(db, bus).Consume(Ctx(Order(orderId, (a.Id, 2), (b.Id, 2))));

    db.ChangeTracker.Clear();
    (await db.Products.FindAsync(a.Id))!.StockQuantity.Should().Be(5);
    (await db.Products.FindAsync(b.Id))!.StockQuantity.Should().Be(1);
    (await db.StockReservations.AnyAsync()).Should().BeFalse();
    await bus.Received(1).PublishAsync(
      Arg.Is<StockReservationFailedEvent>(e =>
        e.OrderId == orderId && e.Reason.Contains("Insufficient stock") && e.Reason.Contains("Scarce")),
      Arg.Any<CancellationToken>());
    await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<StockReservedEvent>(), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task MissingProductIsTreatedAsInsufficientStock()
  {
    using var db = InMemoryDbContextFactory.Create();
    var bus = Substitute.For<IEventBus>();

    await Created(db, bus).Consume(Ctx(Order(Guid.NewGuid(), (Guid.NewGuid(), 1))));

    await bus.Received(1).PublishAsync(Arg.Any<StockReservationFailedEvent>(), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task RedeliveryDoesNotDecrementTwiceAndRepublishes()
  {
    using var db = InMemoryDbContextFactory.Create();
    var a = await SeedProductAsync(db, "A", 5);
    var orderId = Guid.NewGuid();
    var bus = Substitute.For<IEventBus>();
    var consumer = Created(db, bus);
    var evt = Order(orderId, (a.Id, 2));

    await consumer.Consume(Ctx(evt));
    await consumer.Consume(Ctx(evt));

    (await db.Products.FindAsync(a.Id))!.StockQuantity.Should().Be(3);
    (await db.StockReservations.CountAsync()).Should().Be(1);
    await bus.Received(2).PublishAsync(
      Arg.Is<StockReservedEvent>(e => e.OrderId == orderId), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task CancelReleasesReservedQuantitiesAndMarksThemReleased()
  {
    using var db = InMemoryDbContextFactory.Create();
    var a = await SeedProductAsync(db, "A", 5);
    var orderId = Guid.NewGuid();
    await Created(db, Substitute.For<IEventBus>()).Consume(Ctx(Order(orderId, (a.Id, 2))));

    await Cancelled(db).Consume(Ctx(new OrderCancelledEvent { OrderId = orderId, Reason = "x" }));

    (await db.Products.FindAsync(a.Id))!.StockQuantity.Should().Be(5);
    var reservation = await db.StockReservations.SingleAsync();
    reservation.Status.Should().Be(StockReservationStatus.Released);
    reservation.ReleasedAt.Should().NotBeNull();
  }

  [Fact]
  public async Task SecondCancelDeliveryIsNoOp()
  {
    using var db = InMemoryDbContextFactory.Create();
    var a = await SeedProductAsync(db, "A", 5);
    var orderId = Guid.NewGuid();
    await Created(db, Substitute.For<IEventBus>()).Consume(Ctx(Order(orderId, (a.Id, 2))));
    var consumer = Cancelled(db);
    var evt = new OrderCancelledEvent { OrderId = orderId, Reason = "x" };

    await consumer.Consume(Ctx(evt));
    await consumer.Consume(Ctx(evt));

    (await db.Products.FindAsync(a.Id))!.StockQuantity.Should().Be(5);
  }

  [Fact]
  public async Task CancelForOrderWithoutReservationsIsNoOp()
  {
    using var db = InMemoryDbContextFactory.Create();
    var a = await SeedProductAsync(db, "A", 5);

    await Cancelled(db).Consume(Ctx(new OrderCancelledEvent { OrderId = Guid.NewGuid(), Reason = "x" }));

    (await db.Products.FindAsync(a.Id))!.StockQuantity.Should().Be(5);
  }
}
