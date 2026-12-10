using AwesomeAssertions;
using FStore.Basket.Application.Consumers;
using FStore.Basket.Infrastructure.Data;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Basket.UnitTests.Consumers;

public class OrderCreatedConsumerTests
{
  private readonly IBasketRepository _repository = Substitute.For<IBasketRepository>();
  private readonly Guid _userId = Guid.NewGuid();
  private readonly Guid _productId = Guid.NewGuid();
  private readonly Guid _checkoutId = Guid.NewGuid();

  private async Task Deliver(OrderCreatedEvent evt)
  {
    await using var provider = new ServiceCollection()
      .AddSingleton(_repository)
      .AddSingleton(NullLogger<OrderCreatedConsumer>.Instance)
      .AddMassTransitTestHarness(x => x.AddConsumer<OrderCreatedConsumer>())
      .BuildServiceProvider(true);
    var harness = provider.GetRequiredService<MassTransit.Testing.ITestHarness>();
    await harness.Start();
    await harness.Bus.Publish(evt);
    (await harness.Consumed.Any<OrderCreatedEvent>()).Should().BeTrue();
  }

  private OrderCreatedEvent Order(int quantity, Guid? productId = null) => new()
  {
    OrderId = Guid.NewGuid(),
    UserId = _userId,
    Items = [new OrderCreatedItem { ProductId = productId ?? _productId, Quantity = quantity }]
  };

  private void AttemptIs(CheckoutAttemptState state) =>
    _repository.GetCheckoutAttemptAsync(_userId).Returns(
      new CheckoutAttempt(_checkoutId, "fp", state, [new CheckoutAttemptItem(_productId, 2)]));

  [Fact]
  public async Task AMatchingOrderResolvesTheInFlightAttempt()
  {
    AttemptIs(CheckoutAttemptState.InFlight);

    await Deliver(Order(2));

    await _repository.Received(1).ResolveCheckoutAttemptAsync(_userId, _checkoutId);
  }

  [Fact]
  public async Task AnOrderWithDifferentItemsLeavesItUnresolved()
  {
    AttemptIs(CheckoutAttemptState.InFlight);

    await Deliver(Order(3));
    await Deliver(Order(2, Guid.NewGuid()));

    await _repository.DidNotReceiveWithAnyArgs().ResolveCheckoutAttemptAsync(default, default);
  }

  [Fact]
  public async Task NothingHappensWithoutAnAttemptOrForAResolvedOne()
  {
    _repository.GetCheckoutAttemptAsync(_userId).Returns((CheckoutAttempt?)null);
    await Deliver(Order(2));

    AttemptIs(CheckoutAttemptState.Resolved);
    await Deliver(Order(2));

    await _repository.DidNotReceiveWithAnyArgs().ResolveCheckoutAttemptAsync(default, default);
  }
}
