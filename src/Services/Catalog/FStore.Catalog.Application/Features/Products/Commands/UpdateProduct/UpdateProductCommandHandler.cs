using Microsoft.EntityFrameworkCore;
using FStore.Catalog.Infrastructure.Data;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using MediatR;
using Microsoft.Extensions.Logging;

namespace FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;

public class UpdateProductCommandHandler : IRequestHandler<UpdateProductCommand, bool>
{
  private readonly CatalogDbContext _context;
  private readonly IEventBus _eventBus;
  private readonly ICurrentUser _currentUser;
  private readonly ILogger<UpdateProductCommandHandler> _logger;

  public UpdateProductCommandHandler(
    CatalogDbContext context,
    IEventBus eventBus,
    ICurrentUser currentUser,
    ILogger<UpdateProductCommandHandler> logger)
  {
    _context = context;
    _eventBus = eventBus;
    _currentUser = currentUser;
    _logger = logger;
  }

  public async Task<bool> Handle(UpdateProductCommand request, CancellationToken ct)
  {
    // Tracked on purpose: the save below is guarded by Product.RowVersion, so a change made after this
    // ownership check (for example an admin reassigning the owner) fails the save instead of being overwritten.
    var product = await _context.Products
      .Include(p => p.AdditionalImages)
      .FirstOrDefaultAsync(p => p.Id == request.Id, ct);

    if (product is null) return false;

    if (!ProductAccess.CanEdit(product, _currentUser))
      throw new ForbiddenException("You can only edit products you own.");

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

    try
    {
      await _context.SaveChangesAsync(ct);
    }
    catch (DbUpdateConcurrencyException)
    {
      throw new ConflictException("The product was changed by someone else. Reload it and try again.");
    }

    _logger.LogInformation(
      "User {UserId} edited product {ProductId} (owner {OwnerId}, unchanged)",
      _currentUser.UserId, product.Id, product.OwnerId);
    return true;
  }
}
