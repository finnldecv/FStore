using FStore.Basket.Application.Consumers;
using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Data;
using FStore.Catalog.Application.Consumers;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.Infrastructure.Data;
using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Order.Application;
using FStore.Order.Application.Consumers;
using FStore.Order.Application.Consumers.Email;
using FStore.Order.Application.Notifications;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using FStore.Payment.Application.Consumers;
using FStore.Payment.Application.Gateways;
using FStore.Payment.Infrastructure.Data;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FStore.Saga.IntegrationTests;

/// <summary>
/// The whole checkout saga in one process: the real consumers of Order, Catalog, Payment and Basket on the
/// MassTransit test harness (in-memory transport), each service with its own in-memory database.
/// </summary>
public sealed class SagaFixture : IAsyncDisposable
{
  public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

  private readonly ServiceProvider _provider;
  public ITestHarness Harness { get; }
  public FakeBasketRepository Baskets { get; } = new();
  public RecordingEmailSender Emails { get; } = new();

  public SagaFixture()
  {
    var services = new ServiceCollection();
    services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));

    var suffix = Guid.NewGuid().ToString();
    services.AddDbContext<OrderDbContext>(o => o.UseInMemoryDatabase($"order-{suffix}"));
    services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase($"catalog-{suffix}"));
    services.AddDbContext<PaymentDbContext>(o => o.UseInMemoryDatabase($"payment-{suffix}"));

    services.AddApplication(); // Order: MediatR handlers and validation
    services.AddScoped<IPaymentGateway, MockPaymentGateway>();
    services.AddSingleton<IBasketRepository>(Baskets);
    services.AddScoped<IEventBus, MassTransitEventBus>();

    // The email consumers run next to the saga consumers. Their sender records instead of sending.
    services.AddSingleton<IEmailSender>(Emails);
    services.AddSingleton<IUserDirectory, FakeUserDirectory>();
    services.AddScoped<OrderEmailNotifier>();

    services.AddMassTransitTestHarness(x =>
    {
      // The production retry policy: the paid email may need a retry while the saga saves Paid.
      x.AddConfigureEndpointsCallback((_, _, cfg) => cfg.UseMessageRetry(MassTransitExtensions.DefaultRetry));
      x.AddConsumer<BasketCheckoutConsumer>();
      x.AddConsumer<StockReservedConsumer>();
      x.AddConsumer<StockReservationFailedConsumer>();
      x.AddConsumer<PaymentProcessedConsumer>();
      x.AddConsumer<FStore.Catalog.Application.Consumers.OrderCreatedConsumer>()
        .Endpoint(e => e.Name = "catalog-order-created");
      x.AddConsumer<FStore.Basket.Application.Consumers.OrderCreatedConsumer>()
        .Endpoint(e => e.Name = "basket-order-created");
      x.AddConsumer<OrderPaidEmailConsumer>();
      x.AddConsumer<OrderShippedEmailConsumer>();
      x.AddConsumer<OrderDeliveredEmailConsumer>();
      x.AddConsumer<OrderCancelledEmailConsumer>();
      x.AddConsumer<OrderConfirmedConsumer>();
      // Catalog and Basket both consume OrderCancelledEvent: each needs its own queue.
      x.AddConsumer<FStore.Catalog.Application.Consumers.OrderCancelledConsumer>()
        .Endpoint(e => e.Name = "catalog-order-cancelled");
      x.AddConsumer<FStore.Basket.Application.Consumers.OrderCancelledConsumer>()
        .Endpoint(e => e.Name = "basket-order-cancelled");
    });

    _provider = services.BuildServiceProvider(true);
    Harness = _provider.GetRequiredService<ITestHarness>();
  }

  public Task StartAsync() => Harness.Start();

  public async Task<Guid> SeedProductAsync(int stock, decimal price = 10m)
  {
    using var scope = _provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    var product = new Product
    {
      Name = "Test product",
      Price = Money.Usd(price),
      StockQuantity = stock,
      CategoryId = Guid.NewGuid()
    };
    db.Products.Add(product);
    await db.SaveChangesAsync();
    return product.Id;
  }

  public async Task<int> StockOfAsync(Guid productId)
  {
    using var scope = _provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    return await db.Products.AsNoTracking().Where(p => p.Id == productId).Select(p => p.StockQuantity).SingleAsync();
  }

  public async Task<List<(Guid Id, OrderStatus Status)>> OrdersAsync()
  {
    using var scope = _provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    var orders = await db.Orders.AsNoTracking().Select(o => new { o.Id, o.Status }).ToListAsync();
    return orders.Select(o => (o.Id, o.Status)).ToList();
  }

  public async Task<int> PaymentCountAsync()
  {
    using var scope = _provider.CreateScope();
    return await scope.ServiceProvider.GetRequiredService<PaymentDbContext>().PaymentRecords.CountAsync();
  }

  /// <summary>Polls until the single order reaches <paramref name="status"/>, so no test sleeps for a fixed time.</summary>
  public async Task<Guid> WaitForOrderStatusAsync(OrderStatus status)
  {
    try
    {
      await PollAsync(async () =>
      {
        var orders = await OrdersAsync();
        return orders.Count == 1 && orders[0].Status == status;
      });
    }
    catch (TimeoutException)
    {
      var current = string.Join(", ", (await OrdersAsync()).Select(o => o.Status));
      throw new TimeoutException($"Order did not reach {status} within {Timeout}. Current: [{current}]");
    }

    return (await OrdersAsync())[0].Id;
  }

  /// <summary>Checks a condition until it holds or <see cref="Timeout"/> passes. A bounded poll, never a fixed wait.</summary>
  public static async Task PollAsync(Func<Task<bool>> condition)
  {
    var deadline = DateTime.UtcNow + Timeout;
    while (DateTime.UtcNow < deadline)
    {
      if (await condition()) return;
      await Task.Delay(25);
    }
    throw new TimeoutException($"Condition was not met within {Timeout}.");
  }

  public Task PublishCheckoutAsync(Guid userId, Guid checkoutId, Guid productId, int quantity, decimal unitPrice) =>
    Harness.Bus.Publish(new BasketCheckoutEvent
    {
      CheckoutId = checkoutId,
      UserId = userId,
      ShippingAddress = "1 Test Street",
      Items = { new BasketCheckoutItem { ProductId = productId, ProductName = "Test product", UnitPrice = unitPrice, Quantity = quantity } }
    });

  public async ValueTask DisposeAsync()
  {
    await Harness.Stop();
    await _provider.DisposeAsync();
  }
}

/// <summary>Redis stand-in: the same contract, in memory.</summary>
public sealed class FakeBasketRepository : IBasketRepository
{
  private readonly Dictionary<Guid, ShoppingCart> _carts = new();
  private readonly HashSet<Guid> _restored = new();
  private readonly object _gate = new();

  public Task<ShoppingCart?> GetBasketAsync(Guid userId)
  {
    lock (_gate) return Task.FromResult(_carts.GetValueOrDefault(userId));
  }

  public Task SaveBasketAsync(ShoppingCart cart)
  {
    lock (_gate) _carts[cart.UserId] = cart;
    return Task.CompletedTask;
  }

  public Task DeleteBasketAsync(Guid userId)
  {
    lock (_gate) _carts.Remove(userId);
    return Task.CompletedTask;
  }

  public Task<IEnumerable<Guid>> GetUserIdsByProductAsync(Guid productId)
  {
    lock (_gate)
      return Task.FromResult<IEnumerable<Guid>>(
        _carts.Values.Where(c => c.Items.Any(i => i.ProductId == productId)).Select(c => c.UserId).ToList());
  }

  public Task<bool> TryMarkRestoredAsync(Guid orderId)
  {
    lock (_gate) return Task.FromResult(_restored.Add(orderId));
  }

  private readonly Dictionary<Guid, CheckoutAttempt> _attempts = new();

  public Task<CheckoutAttemptResult> BeginCheckoutAttemptAsync(
    Guid userId, string fingerprint, IReadOnlyList<CheckoutAttemptItem> items, Guid candidateCheckoutId)
  {
    lock (_gate)
    {
      if (_attempts.TryGetValue(userId, out var existing) && existing.State == CheckoutAttemptState.InFlight)
        return Task.FromResult(new CheckoutAttemptResult(
          existing.Fingerprint == fingerprint ? CheckoutAttemptOutcome.Reused : CheckoutAttemptOutcome.Blocked,
          existing.CheckoutId));

      _attempts[userId] = new CheckoutAttempt(candidateCheckoutId, fingerprint, CheckoutAttemptState.InFlight, items);
      return Task.FromResult(new CheckoutAttemptResult(CheckoutAttemptOutcome.Created, candidateCheckoutId));
    }
  }

  public Task<CheckoutAttempt?> GetCheckoutAttemptAsync(Guid userId)
  {
    lock (_gate) return Task.FromResult(_attempts.GetValueOrDefault(userId));
  }

  public Task<bool> ResolveCheckoutAttemptAsync(Guid userId, Guid checkoutId)
  {
    lock (_gate)
    {
      if (!_attempts.TryGetValue(userId, out var a) || a.State != CheckoutAttemptState.InFlight || a.CheckoutId != checkoutId)
        return Task.FromResult(false);
      _attempts[userId] = a with { State = CheckoutAttemptState.Resolved };
      return Task.FromResult(true);
    }
  }
}


public sealed class RecordingEmailSender : IEmailSender
{
  private readonly System.Collections.Concurrent.ConcurrentQueue<EmailMessage> _sent = new();

  public IReadOnlyCollection<EmailMessage> Sent => _sent.ToArray();

  /// <summary>When set, every send throws, like a mail relay that is down.</summary>
  public bool Fail { get; set; }
  public int Attempts => _attempts;
  private int _attempts;

  public Task SendAsync(EmailMessage message, CancellationToken ct = default)
  {
    Interlocked.Increment(ref _attempts);
    if (Fail) throw new InvalidOperationException("mail relay down");
    _sent.Enqueue(message);
    return Task.CompletedTask;
  }
}

public sealed class FakeUserDirectory : IUserDirectory
{
  public Task<UserContact?> GetContactAsync(Guid userId, CancellationToken ct = default)
    => Task.FromResult<UserContact?>(new UserContact($"{userId:N}@example.test", "Test Customer"));
}
