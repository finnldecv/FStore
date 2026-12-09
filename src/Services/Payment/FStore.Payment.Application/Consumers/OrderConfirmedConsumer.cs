using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Payment.Application.Gateways;
using FStore.Payment.Domain.Entities;
using FStore.Payment.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Payment.Application.Consumers;

public class OrderConfirmedConsumer : IConsumer<OrderConfirmedEvent>
{
  private readonly PaymentDbContext _db;
  private readonly IPaymentGateway _gateway;
  private readonly IEventBus _eventBus;
  private readonly ILogger<OrderConfirmedConsumer> _logger;

  public OrderConfirmedConsumer(PaymentDbContext db, IPaymentGateway gateway, IEventBus eventBus, ILogger<OrderConfirmedConsumer> logger)
  {
    _db = db;
    _gateway = gateway;
    _eventBus = eventBus;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<OrderConfirmedEvent> context)
  {
    var evt = context.Message;
    _logger.LogInformation("Processing payment for Order {OrderId} Amount: {Amount}", evt.OrderId, evt.TotalAmount);

    // Idempotency: never charge twice for the same order. The unique index on OrderId is the final guard;
    // the result event is already protected by the outbox and inbox, so nothing is published again.
    var alreadyProcessed = await _db.PaymentRecords
      .AsNoTracking()
      .AnyAsync(p => p.OrderId == evt.OrderId, context.CancellationToken);

    if (alreadyProcessed)
    {
      _logger.LogInformation("Payment for Order {OrderId} already processed; skipping", evt.OrderId);
      return;
    }

    var charge = await _gateway.ChargeAsync(evt.OrderId, evt.UserId, evt.TotalAmount, context.CancellationToken);
    var isSuccess = charge.IsSuccessful;
    var failureReason = charge.FailureReason;

    var payment = new PaymentRecord
    {
      OrderId = evt.OrderId,
      UserId = evt.UserId,
      Amount = evt.TotalAmount,
      Status = isSuccess ? "Success" : "Failed",
      FailureReason = failureReason
    };

    _db.PaymentRecords.Add(payment);

    // Result goes to the outbox and is stored by the same save as the payment record.
    await _eventBus.PublishAsync(new PaymentProcessedEvent
    {
      OrderId = evt.OrderId,
      IsSuccessful = isSuccess,
      FailureReason = failureReason
    }, context.CancellationToken);

    await _db.SaveChangesAsync(context.CancellationToken);
  }
}
