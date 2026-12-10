using Microsoft.Extensions.Logging;

namespace FStore.Order.Application.Notifications;

/// <summary>Development and test sender: writes the message to the log and sends nothing.</summary>
public sealed class LoggingEmailSender : IEmailSender
{
  private readonly ILogger<LoggingEmailSender> _logger;

  public LoggingEmailSender(ILogger<LoggingEmailSender> logger) => _logger = logger;

  public Task SendAsync(EmailMessage message, CancellationToken ct = default)
  {
    _logger.LogInformation(
      "Email (not sent, Email:Enabled is false) to {To}: {Subject}\n{Body}",
      message.To, message.Subject, message.TextBody);
    return Task.CompletedTask;
  }
}
