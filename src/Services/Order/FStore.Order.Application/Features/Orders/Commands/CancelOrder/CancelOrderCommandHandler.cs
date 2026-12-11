using FStore.Common.Exceptions;
using FStore.Order.Domain.Enums;
using FStore.Order.Domain.Exceptions;
using FStore.Order.Infrastructure.Data;
using FStore.EventBus;
using FStore.EventBus.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FStore.Order.Application.Features.Orders.Commands.CancelOrder;

public class CancelOrderCommandHandler : IRequestHandler<CancelOrderCommand, bool>
{
    private readonly OrderDbContext _db;
    private readonly IEventBus _eventBus;

    public CancelOrderCommandHandler(OrderDbContext db, IEventBus eventBus)
    {
        _db = db;
        _eventBus = eventBus;
    }

    public async Task<bool> Handle(CancelOrderCommand request, CancellationToken ct)
    {
        var order = await _db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, ct);

        if (order is null) return false;

        // Someone else's order looks exactly like a missing one: 404, never 403.
        if (request.Requester is not null && !request.Requester.CanAccess(order.UserId))
            throw new NotFoundException("Order", request.OrderId);

        // Idempotent: a redelivered or repeated cancel is a no-op.
        if (order.Status == OrderStatus.Cancelled) return true;

        try
        {
            order.MarkAsCancelled(request.Reason);
        }
        catch (InvalidOrderTransitionException ex)
        {
            // Shipped and delivered orders cannot be cancelled: a 409, not a 500.
            throw new ConflictException(ex.Message);
        }

        // Published before SaveChanges so the event lands in the outbox row of the same save: a saved
        // cancellation always has its event (stock release, cart restore, email). Publishing after the
        // save leaves the message in the scoped outbox, which is never flushed, so it is lost.
        await _eventBus.PublishAsync(new OrderCancelledEvent
        {
            OrderId = order.Id,
            UserId = order.UserId,
            Reason = request.Reason,
            Items = order.Items.Select(i => new OrderCancelledItem
            {
                ProductId = i.ProductId,
                ProductName = i.ProductName,
                UnitPrice = i.UnitPrice,
                Quantity = i.Quantity
            }).ToList()
        }, ct);

        await _db.SaveChangesAsync(ct);

        return true;
    }
}