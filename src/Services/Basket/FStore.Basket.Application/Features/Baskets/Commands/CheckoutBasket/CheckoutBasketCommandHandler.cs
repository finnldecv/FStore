using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using MediatR;

namespace FStore.Basket.Application.Features.Baskets.Commands.CheckoutBasket;

public class CheckoutBasketCommandHandler : IRequestHandler<CheckoutBasketCommand, bool>
{
  private readonly IBasketRepository _repository;
  private readonly IEventBus _eventBus;
  private readonly ICatalogClient _catalog;

  public CheckoutBasketCommandHandler(IBasketRepository repository, IEventBus eventBus, ICatalogClient catalog)
  {
    _repository = repository;
    _eventBus = eventBus;
    _catalog = catalog;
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
          UnitPrice = product.Price,
          Quantity = line.Quantity
        });
    }

    if (problems.Count > 0)
      throw new AppException("Cannot checkout: " + string.Join(" ", problems));

    var checkoutEvent = new BasketCheckoutEvent
    {
      // Order creates at most one order per CheckoutId, so a redelivered or repeated publish is harmless.
      CheckoutId = Guid.NewGuid(),
      UserId = request.UserId,
      ShippingAddress = request.ShippingAddress,
      Notes = request.Notes,
      Items = items
    };

    // Publish first, then delete the cart. Redis has no transaction with the bus, so if the delete fails
    // the user keeps a cart whose checkout is already in flight; Order's CheckoutId idempotency absorbs it.
    await _eventBus.PublishAsync(checkoutEvent, ct);

    await _repository.DeleteBasketAsync(request.UserId);

    return true;
  }
}
