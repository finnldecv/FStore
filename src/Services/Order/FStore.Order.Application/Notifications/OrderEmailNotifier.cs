using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Order.Application.Notifications;

/// <summary>Raised when an order is not yet in the status an email needs. Retried by the shared retry policy.</summary>
public sealed class OrderNotReadyException : InvalidOperationException
{
  public OrderNotReadyException(string message) : base(message) { }
}

/// <summary>
/// Sends one order email, once per (order, kind) as far as SMTP allows. Delivery is at-least-once:
/// a completed <see cref="EmailLog"/> row suppresses later deliveries, but a failure after the relay accepted the message
/// and before the row (or the consumer ack) is committed makes the retry send it again. That window is accepted.
/// </summary>
public class OrderEmailNotifier
{
  private readonly OrderDbContext _db;
  private readonly IUserDirectory _users;
  private readonly IEmailSender _sender;
  private readonly ILogger<OrderEmailNotifier> _logger;

  public OrderEmailNotifier(
    OrderDbContext db, IUserDirectory users, IEmailSender sender, ILogger<OrderEmailNotifier> logger)
  {
    _db = db;
    _users = users;
    _sender = sender;
    _logger = logger;
  }

  public async Task NotifyAsync(Guid orderId, OrderEmailKind kind, CancellationToken ct)
  {
    var kindName = kind.ToString();

    if (await _db.EmailLogs.AnyAsync(l => l.OrderId == orderId && l.Kind == kindName, ct))
    {
      _logger.LogInformation("{Kind} email for order {OrderId} was already sent, skipping", kind, orderId);
      return;
    }

    var order = await _db.Orders.AsNoTracking().Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId, ct);
    if (order is null)
    {
      _logger.LogWarning("No {Kind} email for unknown order {OrderId}", kind, orderId);
      return;
    }

    switch (Decide(kind, order.Status))
    {
      case Decision.Skip:
        _logger.LogInformation("No {Kind} email for order {OrderId} in status {Status}", kind, orderId, order.Status);
        return;
      case Decision.Retry:
        throw new OrderNotReadyException($"Order {orderId} is {order.Status}; the {kind} email waits for the status change.");
    }

    var contact = await _users.GetContactAsync(order.UserId, ct);
    if (contact is null)
    {
      // Never retried: the user will not appear later.
      _logger.LogWarning("No {Kind} email for order {OrderId}: user {UserId} has no email address", kind, orderId, order.UserId);
      return;
    }

    await _sender.SendAsync(OrderEmailTemplates.Build(kind, order, contact), ct);

    var entry = _db.EmailLogs.Add(new EmailLog { OrderId = orderId, Kind = kindName });
    try
    {
      await _db.SaveChangesAsync(ct);
    }
    catch (DbUpdateException)
    {
      if (!await AlreadyLoggedAsync(entry.Entity, ct)) throw;

      // A concurrent delivery completed first (the accepted duplicate window). Nothing more to record.
      _logger.LogWarning("{Kind} email for order {OrderId} was sent by two overlapping deliveries", kind, orderId);
    }
  }

  private async Task<bool> AlreadyLoggedAsync(EmailLog attempted, CancellationToken ct)
  {
    _db.Entry(attempted).State = EntityState.Detached;
    return await _db.EmailLogs.AnyAsync(l => l.OrderId == attempted.OrderId && l.Kind == attempted.Kind, ct);
  }

  private enum Decision { Send, Skip, Retry }

  private static Decision Decide(OrderEmailKind kind, OrderStatus status) => kind switch
  {
    OrderEmailKind.Paid => status switch
    {
      OrderStatus.Paid or OrderStatus.Confirmed or OrderStatus.Shipped or OrderStatus.Delivered => Decision.Send,
      // The payment event can arrive before the saga consumer has saved Paid.
      OrderStatus.Pending or OrderStatus.StockReserved => Decision.Retry,
      _ => Decision.Skip
    },
    OrderEmailKind.Shipped => status is OrderStatus.Shipped or OrderStatus.Delivered ? Decision.Send : Decision.Skip,
    OrderEmailKind.Delivered => status == OrderStatus.Delivered ? Decision.Send : Decision.Skip,
    OrderEmailKind.Cancelled => status == OrderStatus.Cancelled ? Decision.Send : Decision.Skip,
    _ => Decision.Skip
  };
}
