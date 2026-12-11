using FStore.Catalog.Infrastructure.Data;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Catalog.Application.Features.Products.Commands.DeleteProduct;

public class DeleteProductCommandHandler : IRequestHandler<DeleteProductCommand, bool>
{
  private readonly CatalogDbContext _context;
  private readonly IEventBus _eventBus;
  private readonly ICurrentUser _currentUser;
  private readonly ILogger<DeleteProductCommandHandler> _logger;

  public DeleteProductCommandHandler(
    CatalogDbContext context,
    IEventBus eventBus,
    ICurrentUser currentUser,
    ILogger<DeleteProductCommandHandler> logger)
  {
    _context = context;
    _eventBus = eventBus;
    _currentUser = currentUser;
    _logger = logger;
  }

  public async Task<bool> Handle(DeleteProductCommand request, CancellationToken ct)
  {
    // Tracked, so the delete is guarded by Product.RowVersion (see UpdateProductCommandHandler).
    var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == request.Id, ct);
    if (product is null) return false;

    if (!ProductAccess.CanDelete(product, _currentUser))
      throw new ForbiddenException("You can only delete products you own.");

    _context.Remove(product);

    // Published before SaveChanges so the event lands in the outbox row of the same save: a deleted
    // product always has its event (Basket drops it), and a conflicting save publishes nothing.
    await _eventBus.PublishAsync(new ProductDeletedEvent
    {
      ProductId = product.Id
    }, ct);

    try
    {
      await _context.SaveChangesAsync(ct);
    }
    catch (DbUpdateConcurrencyException)
    {
      throw new ConflictException("The product was changed by someone else. Reload it and try again.");
    }

    _logger.LogInformation(
      "User {UserId} deleted product {ProductId} (owner {OwnerId})",
      _currentUser.UserId, product.Id, product.OwnerId);

    return true;
  }
}
