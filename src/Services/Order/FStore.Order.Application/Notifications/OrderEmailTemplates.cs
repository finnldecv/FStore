using System.Globalization;
using System.Net;
using System.Text;
using FStore.Order.Domain.Entities;

namespace FStore.Order.Application.Notifications;

/// <summary>Plain-text and HTML bodies for the four order emails. Everything that comes from a user is HTML-encoded.</summary>
public static class OrderEmailTemplates
{
  public static string ShortId(Guid orderId) => orderId.ToString("N")[..8].ToUpperInvariant();

  private static string Money(decimal value) => "$" + value.ToString("N2", CultureInfo.InvariantCulture);

  public static EmailMessage Build(OrderEmailKind kind, OrderEntity order, UserContact contact)
  {
    var id = ShortId(order.Id);

    var (subject, headline) = kind switch
    {
      OrderEmailKind.Paid => ($"Your FStore order #{id} is confirmed", "Thank you! We received your payment."),
      OrderEmailKind.Shipped => ($"Your FStore order #{id} has shipped", "Good news: your order is on its way."),
      OrderEmailKind.Delivered => ($"Your FStore order #{id} was delivered", "Your order has been delivered. We hope you enjoy it."),
      OrderEmailKind.Cancelled => ($"Your FStore order #{id} was cancelled", "Your order was cancelled."),
      _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    var lines = order.Items
      .Select(i => (Text: $"{i.ProductName} x {i.Quantity} - {Money(i.LineTotal)}", i.ProductName, i.Quantity, i.LineTotal))
      .ToList();

    var extra = new List<(string Label, string Value)>();
    if (kind == OrderEmailKind.Cancelled && !string.IsNullOrWhiteSpace(order.CancellationReason))
      extra.Add(("Reason", order.CancellationReason!));
    if (kind is OrderEmailKind.Paid or OrderEmailKind.Shipped)
      extra.Add(("Shipping address", order.ShippingAddress));

    var text = new StringBuilder();
    text.AppendLine($"Hi {contact.DisplayName},").AppendLine().AppendLine(headline).AppendLine();
    text.AppendLine($"Order #{id}");
    foreach (var line in lines) text.AppendLine($"  {line.Text}");
    text.AppendLine($"Total: {Money(order.TotalAmount)}");
    foreach (var (label, value) in extra) text.AppendLine().AppendLine($"{label}: {value}");
    text.AppendLine().AppendLine("FStore");

    static string enc(string value) => WebUtility.HtmlEncode(value);
    var html = new StringBuilder();
    html.Append("<div style=\"font-family:Arial,Helvetica,sans-serif;color:#111;max-width:560px\">");
    html.Append($"<p>Hi {enc(contact.DisplayName)},</p><p>{enc(headline)}</p>");
    html.Append($"<p><strong>Order #{id}</strong></p><table style=\"border-collapse:collapse;width:100%\">");
    foreach (var line in lines)
      html.Append($"<tr><td style=\"padding:4px 0\">{enc(line.ProductName)} &times; {line.Quantity}</td><td style=\"text-align:right\">{enc(Money(line.LineTotal))}</td></tr>");
    html.Append($"<tr><td style=\"padding-top:8px\"><strong>Total</strong></td><td style=\"text-align:right;padding-top:8px\"><strong>{enc(Money(order.TotalAmount))}</strong></td></tr></table>");
    foreach (var (label, value) in extra) html.Append($"<p><strong>{enc(label)}:</strong> {enc(value)}</p>");
    html.Append("<p>FStore</p></div>");

    return new EmailMessage(contact.Email, contact.DisplayName, subject, text.ToString(), html.ToString());
  }
}
