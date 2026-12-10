using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;

namespace FStore.Basket.Application.Features.Baskets.Commands.CheckoutBasket;

public class CheckoutBasketCommandHandler : IRequestHandler<CheckoutBasketCommand, bool>
{
  private readonly IBasketRepository _repository;
  private readonly IEventBus _eventBus;
  private readonly ICatalogClient _catalog;
  private readonly BasketCheckoutOptions _options;
  private readonly ILogger<CheckoutBasketCommandHandler> _logger;

  public const string UnconfirmedMessage =
    "We could not confirm your order. Please retry this checkout; if the issue persists, contact support before starting a new checkout.";

  public const string PreviousCheckoutPendingMessage =
    "Your previous checkout is still being confirmed. Please wait a moment and retry the same checkout, or contact support.";

  public CheckoutBasketCommandHandler(
    IBasketRepository repository,
    IEventBus eventBus,
    ICatalogClient catalog,
    IOptions<BasketCheckoutOptions> options,
    ILogger<CheckoutBasketCommandHandler> logger)
  {
    _repository = repository;
    _eventBus = eventBus;
    _catalog = catalog;
    _options = options.Value;
    _logger = logger;
  }

  public async Task<bool> Handle(CheckoutBasketCommand request, CancellationToken ct)
  {
    if (string.IsNullOrWhiteSpace(request.ShippingAddress))
      throw new AppException("ShippingAddress is required.");
    if (request.ShippingAddress.Length > 500 || request.Notes?.Length > 2000)
      throw new AppException("ShippingAddress (max 500) or Notes (max 2000) is too long.");

    var basket = await _repository.GetBasketAsync(request.UserId);

    if (basket is null || !basket.Items.Any())
      return false;

    // Prices stored in the cart are never trusted: re-fetch every line from Catalog, bypassing the cache.
    var items = new List<BasketCheckoutItem>();
    var problems = new List<string>();

    foreach (var line in basket.Items)
    {
      var product = await _catalog.GetProductAsync(line.ProductId, bypassCache: true, ct);

      if (product is null)
        problems.Add($"'{line.ProductName}' is no longer available.");
      else if (line.Quantity > product.StockQuantity)
        problems.Add($"'{product.Name}': only {product.StockQuantity} in stock, {line.Quantity} in your basket.");
      else
        items.Add(new BasketCheckoutItem
        {
          ProductId = product.Id,
          ProductName = product.Name,
          UnitPrice = product.EffectivePrice,
          Quantity = line.Quantity
        });
    }

    if (problems.Count > 0)
      throw new AppException("Cannot checkout: " + string.Join(" ", problems));

    // One attempt per user in Redis. A retry with the same cart, address and notes reuses its CheckoutId, so a publish
    // that timed out but was delivered later still ends in a single order (Order's unique CheckoutId check).
    var attemptItems = basket.Items
      .GroupBy(i => i.ProductId)
      .Select(g => new CheckoutAttemptItem(g.Key, g.Sum(i => i.Quantity)))
      .OrderBy(i => i.ProductId)
      .ToList();

    var attempt = await _repository.BeginCheckoutAttemptAsync(
      request.UserId,
      Fingerprint(attemptItems, request.ShippingAddress, request.Notes),
      attemptItems,
      Guid.NewGuid());

    if (attempt.Outcome == CheckoutAttemptOutcome.Blocked)
    {
      _logger.LogWarning(
        "Checkout of user {UserId} changed while attempt {CheckoutId} is unresolved; rejected", request.UserId, attempt.CheckoutId);
      throw new ConflictException(PreviousCheckoutPendingMessage);
    }

    var checkoutEvent = new BasketCheckoutEvent
    {
      CheckoutId = attempt.CheckoutId,
      UserId = request.UserId,
      ShippingAddress = request.ShippingAddress,
      Notes = request.Notes,
      Items = items
    };

    // Bound the publish: with the broker down it would otherwise hang. A timeout leaves the attempt unresolved, because
    // the event may still be delivered later. The cart is kept so the same checkout can be retried.
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(_options.PublishTimeoutSeconds));

    try
    {
      await _eventBus.PublishAsync(checkoutEvent, timeout.Token);
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      _logger.LogWarning("Publishing checkout {CheckoutId} timed out after {Seconds}s", attempt.CheckoutId, _options.PublishTimeoutSeconds);
      throw new ServiceUnavailableException(UnconfirmedMessage);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      _logger.LogWarning(ex, "Publishing checkout {CheckoutId} failed", attempt.CheckoutId);
      throw new ServiceUnavailableException(UnconfirmedMessage);
    }

    // The attempt stays in flight: the broker accepting the event does not prove an order exists. Basket's
    // OrderCreatedConsumer resolves it. If this delete fails, a repeat call reuses the same CheckoutId.
    await _repository.DeleteBasketAsync(request.UserId);

    return true;
  }

  /// <summary>Same lines (product and quantity), address and notes give the same fingerprint, whatever the line order.</summary>
  public static string Fingerprint(IEnumerable<CheckoutAttemptItem> items, string shippingAddress, string? notes)
  {
    var canonical = string.Join('|',
      items.OrderBy(i => i.ProductId).Select(i => $"{i.ProductId:N}:{i.Quantity}"))
      + "\n" + shippingAddress.Trim() + "\n" + (notes?.Trim() ?? string.Empty);
    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
  }
}
