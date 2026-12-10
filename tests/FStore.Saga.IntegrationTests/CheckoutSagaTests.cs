using AwesomeAssertions;
using FStore.Basket.Infrastructure.Data;
using FStore.EventBus.Events;
using FStore.Order.Domain.Enums;
using MassTransit.Testing;

namespace FStore.Saga.IntegrationTests;

public class CheckoutSagaTests : IAsyncLifetime
{
  private readonly SagaFixture _saga = new();

  public Task InitializeAsync() => _saga.StartAsync();
  public async Task DisposeAsync() => await _saga.DisposeAsync();

  [Fact]
  public async Task Checkout_ReachesPaid_AndStockIsReservedOnce()
  {
    var productId = await _saga.SeedProductAsync(stock: 10);

    await _saga.PublishCheckoutAsync(Guid.NewGuid(), Guid.NewGuid(), productId, quantity: 3, unitPrice: 10m);

    await _saga.WaitForOrderStatusAsync(OrderStatus.Paid);

    (await _saga.StockOfAsync(productId)).Should().Be(7);
    (await _saga.PaymentCountAsync()).Should().Be(1);
    (await _saga.Harness.Consumed.Any<OrderConfirmedEvent>(x => x.Context.Message.TotalAmount == 30m)).Should().BeTrue();
    (await _saga.Harness.Consumed.Any<PaymentProcessedEvent>(x => x.Context.Message.IsSuccessful)).Should().BeTrue();
    (await _saga.Harness.Published.Any<OrderCancelledEvent>()).Should().BeFalse();

    // One "confirmed" email for the paid order, and nothing else.
    await SagaFixture.PollAsync(() => Task.FromResult(_saga.Emails.Sent.Count >= 1));
    await Task.Delay(300);
    _saga.Emails.Sent.Should().ContainSingle().Which.Subject.Should().Contain("is confirmed");
  }

  [Fact]
  public async Task ABrokenMailRelayNeverChangesOrBlocksTheOrder()
  {
    _saga.Emails.Fail = true;
    var productId = await _saga.SeedProductAsync(stock: 10);

    await _saga.PublishCheckoutAsync(Guid.NewGuid(), Guid.NewGuid(), productId, quantity: 3, unitPrice: 10m);

    await _saga.WaitForOrderStatusAsync(OrderStatus.Paid);
    await SagaFixture.PollAsync(() => Task.FromResult(_saga.Emails.Attempts >= 1));
    _saga.Emails.Sent.Should().BeEmpty();
    (await _saga.StockOfAsync(productId)).Should().Be(7);
  }

  [Fact]
  public async Task TheCreatedOrderResolvesTheUsersInFlightCheckoutAttempt()
  {
    var productId = await _saga.SeedProductAsync(stock: 10);
    var userId = Guid.NewGuid();
    var checkoutId = Guid.NewGuid();
    await _saga.Baskets.BeginCheckoutAttemptAsync(userId, "fp", [new CheckoutAttemptItem(productId, 3)], checkoutId);

    await _saga.PublishCheckoutAsync(userId, checkoutId, productId, quantity: 3, unitPrice: 10m);

    await SagaFixture.PollAsync(async () =>
      (await _saga.Baskets.GetCheckoutAttemptAsync(userId))!.State == CheckoutAttemptState.Resolved);
  }

  [Fact]
  public async Task DeclinedPayment_CancelsOrder_ReleasesStock_AndRestoresCart()
  {
    var userId = Guid.NewGuid();
    var productId = await _saga.SeedProductAsync(stock: 5, price: 6000m);

    // 2 x 6000 = 12000, above the mock gateway's 10000 limit.
    await _saga.PublishCheckoutAsync(userId, Guid.NewGuid(), productId, quantity: 2, unitPrice: 6000m);

    await _saga.WaitForOrderStatusAsync(OrderStatus.Cancelled);

    // Catalog (release stock) and Basket (restore cart) both consume the cancel event: wait for each effect.
    await WaitUntilAsync(async () => await _saga.StockOfAsync(productId) == 5);
    await WaitUntilAsync(async () => await _saga.Baskets.GetBasketAsync(userId) is not null);

    (await _saga.StockOfAsync(productId)).Should().Be(5);
    var cart = await _saga.Baskets.GetBasketAsync(userId);
    cart.Should().NotBeNull();
    cart!.Items.Should().ContainSingle(i => i.ProductId == productId && i.Quantity == 2);

    // The customer is told once that the order was cancelled, with the reason, and never that it was paid.
    await SagaFixture.PollAsync(() => Task.FromResult(_saga.Emails.Sent.Count >= 1));
    await Task.Delay(300);
    var email = _saga.Emails.Sent.Should().ContainSingle().Subject;
    email.Subject.Should().Contain("was cancelled");
    email.TextBody.Should().Contain("Reason:");
  }

  [Fact]
  public async Task InsufficientStock_CancelsOrder_AndChangesNoStock()
  {
    var userId = Guid.NewGuid();
    var productId = await _saga.SeedProductAsync(stock: 1);

    await _saga.PublishCheckoutAsync(userId, Guid.NewGuid(), productId, quantity: 4, unitPrice: 10m);

    await _saga.WaitForOrderStatusAsync(OrderStatus.Cancelled);

    (await _saga.StockOfAsync(productId)).Should().Be(1);
    (await _saga.PaymentCountAsync()).Should().Be(0);
    (await _saga.Harness.Consumed.Any<StockReservationFailedEvent>()).Should().BeTrue();
    (await _saga.Harness.Published.Any<StockReservedEvent>()).Should().BeFalse();
    await WaitUntilAsync(async () => (await _saga.Baskets.GetBasketAsync(userId)) is not null);
  }

  [Fact]
  public async Task RedeliveredCheckoutWithSameCheckoutId_GivesOneOrderAndOneCharge()
  {
    var productId = await _saga.SeedProductAsync(stock: 10);
    var userId = Guid.NewGuid();
    var checkoutId = Guid.NewGuid();

    await _saga.PublishCheckoutAsync(userId, checkoutId, productId, quantity: 2, unitPrice: 10m);
    await _saga.WaitForOrderStatusAsync(OrderStatus.Paid);

    // A new message id, same CheckoutId: what a broker redelivery after a lost ack looks like.
    await _saga.PublishCheckoutAsync(userId, checkoutId, productId, quantity: 2, unitPrice: 10m);
    await _saga.Harness.InactivityTask;

    (await _saga.OrdersAsync()).Should().ContainSingle();
    (await _saga.StockOfAsync(productId)).Should().Be(8);
    (await _saga.PaymentCountAsync()).Should().Be(1);
  }

  /// <summary>Polls a condition for the saga's asynchronous tail (no fixed delay).</summary>
  private async Task WaitUntilAsync(Func<Task<bool>> condition)
  {
    await SagaFixture.PollAsync(condition);
  }
}
