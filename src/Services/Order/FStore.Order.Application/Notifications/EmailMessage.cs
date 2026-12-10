namespace FStore.Order.Application.Notifications;

public sealed record EmailMessage(
  string To,
  string? ToName,
  string Subject,
  string TextBody,
  string HtmlBody);
