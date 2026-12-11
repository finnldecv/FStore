using FStore.Catalog.Infrastructure.Data;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Catalog.Application.Features.Products.Commands.AssignProductOwner;

public class AssignProductOwnerCommandHandler : IRequestHandler<AssignProductOwnerCommand, bool>
{
  private readonly CatalogDbContext _context;
  private readonly ICurrentUser _currentUser;
  private readonly ILogger<AssignProductOwnerCommandHandler> _logger;

  public AssignProductOwnerCommandHandler(
    CatalogDbContext context,
    ICurrentUser currentUser,
    ILogger<AssignProductOwnerCommandHandler> logger)
  {
    _context = context;
    _currentUser = currentUser;
    _logger = logger;
  }

  public async Task<bool> Handle(AssignProductOwnerCommand request, CancellationToken ct)
  {
    // Defence in depth: the route is AdminOnly, and the handler checks the permission again.
    if (!_currentUser.HasPermission(Permissions.ProductsEditAny))
      throw new ForbiddenException("Only an admin can change a product's owner.");

    if (request.OwnerId == Guid.Empty)
      throw new AppException("ownerId must be a user id, or null to clear the owner.");

    var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == request.ProductId, ct);
    if (product is null) return false;

    var oldOwner = product.OwnerId;
    product.AssignOwner(request.OwnerId);
    try
    {
      await _context.SaveChangesAsync(ct);
    }
    catch (DbUpdateConcurrencyException)
    {
      throw new ConflictException("The product was changed by someone else. Reload it and try again.");
    }

    _logger.LogInformation(
      "Admin {UserId} changed the owner of product {ProductId} ({OldOwnerId} -> {NewOwnerId})",
      _currentUser.UserId, product.Id, oldOwner, request.OwnerId);
    return true;
  }
}
