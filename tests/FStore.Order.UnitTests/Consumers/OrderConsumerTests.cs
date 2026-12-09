using AwesomeAssertions;
using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Order.Application.Consumers;
using FStore.Order.Application.Features.Orders.Commands.CancelOrder;
using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using FStore.Order.UnitTests.TestHelpers;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Order.UnitTests.Consumers;

public class OrderConsumerTests
{
    private static async Task<OrderEntity> SeedAsync(OrderDbContext db, Action<OrderEntity>? configure = null)
    {
        var order = new OrderEntity { UserId = Guid.NewGuid(), ShippingAddress = "X" };
        order.AddItem(Guid.NewGuid(), "Laptop", 100m, 2);
        order.AddItem(Guid.NewGuid(), "Mouse", 25m, 1);
        configure?.Invoke(order);
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    private static ConsumeContext<T> Ctx<T>(T message) where T : class
    {
        var ctx = Substitute.For<ConsumeContext<T>>();
        ctx.Message.Returns(message);
        ctx.CancellationToken.Returns(CancellationToken.None);
        return ctx;
    }

    private static IMediator RealCancelMediator(OrderDbContext db, IEventBus bus)
    {
        var handler = new CancelOrderCommandHandler(db, bus);
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<IRequest<bool>>(), Arg.Any<CancellationToken>())
            .Returns(ci => handler.Handle((CancelOrderCommand)ci.Arg<IRequest<bool>>(), ci.Arg<CancellationToken>()));
        return mediator;
    }

    private static StockReservedConsumer StockReserved(OrderDbContext db, IEventBus bus) =>
        new(db, bus, NullLogger<StockReservedConsumer>.Instance);

    private static PaymentProcessedConsumer Payment(OrderDbContext db, IEventBus bus) =>
        new(db, RealCancelMediator(db, bus), NullLogger<PaymentProcessedConsumer>.Instance);

    // --- StockReservedConsumer ---

    [Fact]
    public async Task StockReservedFromPendingMovesToStockReservedAndPublishesOrderConfirmed()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db);
        var bus = Substitute.For<IEventBus>();

        await StockReserved(db, bus).Consume(Ctx(new StockReservedEvent { OrderId = order.Id }));

        (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.StockReserved);
        await bus.Received(1).PublishAsync(
            Arg.Is<OrderConfirmedEvent>(e =>
                e.OrderId == order.Id && e.UserId == order.UserId && e.TotalAmount == 225m),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StockReservedRedeliveryRepublishesOrderConfirmed()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => o.MarkAsStockReserved());
        var bus = Substitute.For<IEventBus>();

        await StockReserved(db, bus).Consume(Ctx(new StockReservedEvent { OrderId = order.Id }));

        (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.StockReserved);
        await bus.Received(1).PublishAsync(Arg.Any<OrderConfirmedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StockReservedIgnoresCancelledOrder()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => o.MarkAsCancelled("user"));
        var bus = Substitute.For<IEventBus>();

        await StockReserved(db, bus).Consume(Ctx(new StockReservedEvent { OrderId = order.Id }));

        (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.Cancelled);
        await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderConfirmedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StockReservedForMissingOrderDoesNothing()
    {
        using var db = InMemoryDbContextFactory.Create();
        var bus = Substitute.For<IEventBus>();

        await StockReserved(db, bus).Consume(Ctx(new StockReservedEvent { OrderId = Guid.NewGuid() }));

        await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderConfirmedEvent>(), Arg.Any<CancellationToken>());
    }

    // --- PaymentProcessedConsumer ---

    [Fact]
    public async Task PaymentSuccessMarksOrderPaid()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => o.MarkAsStockReserved());
        var bus = Substitute.For<IEventBus>();

        await Payment(db, bus).Consume(Ctx(new PaymentProcessedEvent { OrderId = order.Id, IsSuccessful = true }));

        (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.Paid);
        await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderCancelledEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PaymentFailureCancelsOrderAndPublishesEventWithItems()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => o.MarkAsStockReserved());
        var bus = Substitute.For<IEventBus>();

        await Payment(db, bus).Consume(Ctx(new PaymentProcessedEvent
        {
            OrderId = order.Id,
            IsSuccessful = false,
            FailureReason = "Credit card declined"
        }));

        var updated = await db.Orders.FindAsync(order.Id);
        updated!.Status.Should().Be(OrderStatus.Cancelled);
        updated.CancellationReason.Should().Contain("declined");
        await bus.Received(1).PublishAsync(
            Arg.Is<OrderCancelledEvent>(e => e.OrderId == order.Id && e.Items.Count == 2),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PaymentDuplicateSuccessIsNoOp()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => { o.MarkAsStockReserved(); o.MarkAsPaid(); });
        var bus = Substitute.For<IEventBus>();

        var act = () => Payment(db, bus).Consume(Ctx(new PaymentProcessedEvent { OrderId = order.Id, IsSuccessful = true }));

        await act.Should().NotThrowAsync();
        (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.Paid);
    }

    [Fact]
    public async Task PaymentDuplicateFailureIsNoOp()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => { o.MarkAsStockReserved(); o.MarkAsCancelled("declined"); });
        var bus = Substitute.For<IEventBus>();

        await Payment(db, bus).Consume(Ctx(new PaymentProcessedEvent { OrderId = order.Id, IsSuccessful = false, FailureReason = "declined" }));

        await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderCancelledEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PaymentSuccessForUserCancelledOrderDoesNotThrowOrChangeStatus()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => { o.MarkAsStockReserved(); o.MarkAsCancelled("user"); });
        var bus = Substitute.For<IEventBus>();

        var act = () => Payment(db, bus).Consume(Ctx(new PaymentProcessedEvent { OrderId = order.Id, IsSuccessful = true }));

        await act.Should().NotThrowAsync();
        (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.Cancelled);
    }

    // --- StockReservationFailedConsumer ---

    [Fact]
    public async Task StockFailureCancelsPendingOrder()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db);
        var bus = Substitute.For<IEventBus>();
        var consumer = new StockReservationFailedConsumer(db, RealCancelMediator(db, bus), NullLogger<StockReservationFailedConsumer>.Instance);

        await consumer.Consume(Ctx(new StockReservationFailedEvent { OrderId = order.Id, Reason = "Insufficient stock for Laptop" }));

        var updated = await db.Orders.FindAsync(order.Id);
        updated!.Status.Should().Be(OrderStatus.Cancelled);
        updated.CancellationReason.Should().Contain("Insufficient stock");
        await bus.Received(1).PublishAsync(Arg.Any<OrderCancelledEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StockFailureIgnoredWhenOrderNotPending()
    {
        using var db = InMemoryDbContextFactory.Create();
        var order = await SeedAsync(db, o => o.MarkAsStockReserved());
        var bus = Substitute.For<IEventBus>();
        var consumer = new StockReservationFailedConsumer(db, RealCancelMediator(db, bus), NullLogger<StockReservationFailedConsumer>.Instance);

        await consumer.Consume(Ctx(new StockReservationFailedEvent { OrderId = order.Id, Reason = "x" }));

        (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.StockReserved);
        await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<OrderCancelledEvent>(), Arg.Any<CancellationToken>());
    }
}
