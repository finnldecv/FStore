namespace FStore.Order.Domain.Entities;

/// <summary>
/// Written after the mail relay accepted an order email. (<see cref="OrderId"/>, <see cref="Kind"/>) is unique, so a
/// redelivered event no longer sends the message again. SMTP and SQL cannot commit together, so a failure between
/// "relay accepted" and this row (or two overlapping deliveries) can still duplicate a message: delivery is at-least-once.
/// </summary>
public class EmailLog
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid OrderId { get; set; }

  /// <summary>Paid, Shipped, Delivered or Cancelled.</summary>
  public string Kind { get; set; } = string.Empty;

  public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
