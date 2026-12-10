namespace FStore.Order.Application.Notifications;

/// <summary>Sends one message. Throws when the relay does not accept it, so the consumer is retried.</summary>
public interface IEmailSender
{
  Task SendAsync(EmailMessage message, CancellationToken ct = default);
}
