using Microsoft.EntityFrameworkCore;
using FStore.Catalog.Infrastructure.Data;
using FStore.EventBus;
using FStore.EventBus.Events;
using MediatR;

namespace FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;

public class UpdateProductCommandHandler : IRequestHandler<UpdateProductCommand, bool>
{
  private readonly CatalogDbContext _context;
  private readonly IEventBus _eventBus;

  public UpdateProductCommandHandler(CatalogDbContext context, IEventBus eventBus)
  {
    _context = context;
    _eventBus = eventBus;
  }
  public async Task<bool> Handle(UpdateProductCommand request, CancellationToken ct)
  {
    var product = await _context.Products
      .Include(p => p.AdditionalImages)
      .FirstOrDefaultAsync(p => p.Id == request.Id, ct);

    if (product is null) return false;

    var oldPrice = product.Price.Amount;
    var oldEffective = product.EffectivePrice;

    product.Name = request.Name;
    product.Description = request.Description;
    product.ChangePrice(request.Price);
    product.SetSalePrice(request.SalePrice);
    product.SetAdditionalImages(ProductImageInput.Clean(request.AdditionalImageUrls));
    product.StockQuantity = request.StockQuantity;
    product.CategoryId = request.CategoryId;
    product.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
    product.UpdatedAt = DateTime.UtcNow;

    if (oldPrice != request.Price || oldEffective != product.EffectivePrice)
    {
      await _eventBus.PublishAsync(new ProductPriceChangedEvent
      {
        ProductId = product.Id,
        ProductName = product.Name,
        OldPrice = oldPrice,
        NewPrice = request.Price,
        SalePrice = product.SalePrice
      }, ct);
    }

    await _context.SaveChangesAsync(ct);
    return true;
  }
}