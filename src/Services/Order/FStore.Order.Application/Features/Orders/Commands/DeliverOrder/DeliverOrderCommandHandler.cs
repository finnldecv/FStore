using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Order.Application.Features.Orders.DTOs;
using FStore.Order.Domain.Exceptions;
using FStore.Order.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Order.Application.Features.Orders.Commands.DeliverOrder;

public class DeliverOrderCommandHandler : IRequestHandler<DeliverOrderCommand, OrderDto>
{
  private readonly OrderDbContext _db;
  private readonly IEventBus _eventBus;
  private readonly ILogger<DeliverOrderCommandHandler> _logger;

  public DeliverOrderCommandHandler(OrderDbContext db, IEventBus eventBus, ILogger<DeliverOrderCommandHandler> logger)
  {
    _db = db;
    _eventBus = eventBus;
    _logger = logger;
  }

  public async Task<OrderDto> Handle(DeliverOrderCommand request, CancellationToken ct)
  {
    var order = await _db.Orders
      .Include(o => o.Items)
      .FirstOrDefaultAsync(o => o.Id == request.OrderId, ct)
      ?? throw new NotFoundException("Order", request.OrderId);

    var oldStatus = order.Status;

    try
    {
      order.MarkAsDelivered();
    }
    catch (InvalidOrderTransitionException ex)
    {
      // A repeat (already done) is a 409 too, so the admin page can say "already done".
      throw new ConflictException(ex.Message);
    }

    // Published before SaveChanges so the event lands in the outbox row of the same save: a saved
    // status always has its event, and a conflicting save publishes nothing.
    await _eventBus.PublishAsync(new OrderDeliveredEvent
    {
      OrderId = order.Id,
      UserId = order.UserId,
      OccurredAt = order.UpdatedAt ?? DateTime.UtcNow
    }, ct);

    try
    {
      await _db.SaveChangesAsync(ct);
    }
    catch (DbUpdateConcurrencyException)
    {
      // Someone else changed the status between our read and our write.
      throw new ConflictException("The order was changed by someone else. Reload it and try again.");
    }

    _logger.LogInformation(
      "Admin {AdminUserId} changed order {OrderId} from {OldStatus} to {NewStatus}",
      request.AdminUserId, order.Id, oldStatus, order.Status);

    return order.ToDto();
  }
}
