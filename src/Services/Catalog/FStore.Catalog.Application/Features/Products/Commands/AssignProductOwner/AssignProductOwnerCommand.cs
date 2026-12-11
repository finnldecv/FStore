using MediatR;

namespace FStore.Catalog.Application.Features.Products.Commands.AssignProductOwner;

/// <summary>Admin only. Sets the owner, or clears it with null (the product becomes Admin-managed).</summary>
public record AssignProductOwnerCommand(Guid ProductId, Guid? OwnerId) : IRequest<bool>;
