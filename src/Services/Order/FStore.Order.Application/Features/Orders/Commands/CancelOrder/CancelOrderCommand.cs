using MediatR;

namespace FStore.Order.Application.Features.Orders.Commands.CancelOrder;

/// <param name="Requester">
/// The user cancelling. Ownership is enforced when set. The saga (payment declined, etc.) passes null.
/// </param>
public record CancelOrderCommand(Guid OrderId, string Reason, Requester? Requester = null) : IRequest<bool>;