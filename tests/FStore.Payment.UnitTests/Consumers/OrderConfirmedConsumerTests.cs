using AwesomeAssertions;
using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Payment.Application.Consumers;
using FStore.Payment.Application.Gateways;
using FStore.Payment.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Payment.UnitTests.Consumers;

public class OrderConfirmedConsumerTests
{
  private static PaymentDbContext NewDb() =>
    new(new DbContextOptionsBuilder<PaymentDbContext>()
      .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

  private static ConsumeContext<OrderConfirmedEvent> Ctx(OrderConfirmedEvent evt)
  {
    var ctx = Substitute.For<ConsumeContext<OrderConfirmedEvent>>();
    ctx.Message.Returns(evt);
    ctx.CancellationToken.Returns(CancellationToken.None);
    return ctx;
  }

  private static OrderConfirmedEvent Order(decimal total, Guid? id = null) =>
    new() { OrderId = id ?? Guid.NewGuid(), UserId = Guid.NewGuid(), TotalAmount = total };

  [Fact]
  public async Task AmountWithinLimitSucceeds()
  {
    using var db = NewDb();
    var bus = Substitute.For<IEventBus>();
    var evt = Order(10000m);

    await new OrderConfirmedConsumer(db, new MockPaymentGateway(), bus, NullLogger<OrderConfirmedConsumer>.Instance).Consume(Ctx(evt));

    (await db.PaymentRecords.SingleAsync()).Status.Should().Be("Success");
    await bus.Received(1).PublishAsync(
      Arg.Is<PaymentProcessedEvent>(e => e.OrderId == evt.OrderId && e.IsSuccessful && e.FailureReason == null),
      Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task AmountOverLimitIsDeclined()
  {
    using var db = NewDb();
    var bus = Substitute.For<IEventBus>();
    var evt = Order(10000.01m);

    await new OrderConfirmedConsumer(db, new MockPaymentGateway(), bus, NullLogger<OrderConfirmedConsumer>.Instance).Consume(Ctx(evt));

    (await db.PaymentRecords.SingleAsync()).Status.Should().Be("Failed");
    await bus.Received(1).PublishAsync(
      Arg.Is<PaymentProcessedEvent>(e => !e.IsSuccessful && e.FailureReason!.Contains("declined")),
      Arg.Any<CancellationToken>());
  }

  [Theory]
  [InlineData(100)]
  [InlineData(20000)]
  public async Task SecondDeliveryRecordsOnePaymentAndChargesAndPublishesOnce(int total)
  {
    using var db = NewDb();
    var bus = Substitute.For<IEventBus>();
    var gateway = Substitute.For<IPaymentGateway>();
    gateway.ChargeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<decimal>(), Arg.Any<CancellationToken>())
      .Returns(new PaymentResult(total <= 10000, null));
    var consumer = new OrderConfirmedConsumer(db, gateway, bus, NullLogger<OrderConfirmedConsumer>.Instance);
    var evt = Order(total);

    await consumer.Consume(Ctx(evt));
    await consumer.Consume(Ctx(evt));

    (await db.PaymentRecords.CountAsync()).Should().Be(1);
    await gateway.Received(1).ChargeAsync(evt.OrderId, evt.UserId, evt.TotalAmount, Arg.Any<CancellationToken>());
    await bus.Received(1).PublishAsync(Arg.Any<PaymentProcessedEvent>(), Arg.Any<CancellationToken>());
  }

  [Theory]
  [InlineData(0.01, true)]
  [InlineData(10000, true)]
  [InlineData(10000.01, false)]
  public async Task MockGatewayKeepsTheApproveDeclineRule(double amount, bool approved)
  {
    var result = await new MockPaymentGateway().ChargeAsync(Guid.NewGuid(), Guid.NewGuid(), (decimal)amount);

    result.IsSuccessful.Should().Be(approved);
    (result.FailureReason is null).Should().Be(approved);
  }
}
