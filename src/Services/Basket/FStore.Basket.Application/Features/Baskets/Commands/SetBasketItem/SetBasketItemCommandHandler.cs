using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using FStore.Common.Exceptions;
using MediatR;

namespace FStore.Basket.Application.Features.Baskets.Commands.SetBasketItem;

public class SetBasketItemCommandHandler : IRequestHandler<SetBasketItemCommand, ShoppingCart>
{
  public const int MaxQuantity = 99;

  private readonly IBasketRepository _repository;
  private readonly ICatalogClient _catalog;

  public SetBasketItemCommandHandler(IBasketRepository repository, ICatalogClient catalog)
  {
    _repository = repository;
    _catalog = catalog;
  }

  public async Task<ShoppingCart> Handle(SetBasketItemCommand request, CancellationToken ct)
  {
    if (request.ProductId == Guid.Empty)
      throw new AppException("ProductId is required.");
    if (request.Quantity < 0 || request.Quantity > MaxQuantity)
      throw new AppException($"Quantity must be between 0 and {MaxQuantity}.");

    var cart = await _repository.GetBasketAsync(request.UserId)
      ?? new ShoppingCart { UserId = request.UserId };

    var line = cart.Items.FirstOrDefault(i => i.ProductId == request.ProductId);

    if (request.Quantity == 0)
    {
      if (line is not null) cart.Items.Remove(line);
    }
    else
    {
      var product = await _catalog.GetProductAsync(request.ProductId, ct: ct)
        ?? throw new NotFoundException("Product", request.ProductId);

      if (request.Quantity > product.StockQuantity)
        throw new AppException(
          $"Only {product.StockQuantity} of '{product.Name}' are in stock; {request.Quantity} requested.");

      if (line is null)
      {
        line = new ShoppingCartItem { ProductId = product.Id };
        cart.Items.Add(line);
      }

      line.ProductName = product.Name;
      line.Price = product.EffectivePrice;
      line.Quantity = request.Quantity;
    }

    if (cart.Items.Count == 0)
    {
      await _repository.DeleteBasketAsync(request.UserId);
      return cart;
    }

    await _repository.SaveBasketAsync(cart);
    return cart;
  }
}
