using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using Microsoft.Extensions.Options;

namespace FStore.Order.Application.Notifications;

/// <summary>Sends through an SMTP relay. Delivery is at-least-once: see <see cref="Domain.Entities.EmailLog"/>.</summary>
public sealed class SmtpEmailSender : IEmailSender
{
  private readonly EmailOptions _options;

  public SmtpEmailSender(IOptions<EmailOptions> options) => _options = options.Value;

  public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
  {
    using var mail = new MailMessage
    {
      From = new MailAddress(_options.From),
      Subject = message.Subject,
      Body = message.TextBody,
      IsBodyHtml = false
    };
    mail.To.Add(message.ToName is { Length: > 0 }
      ? new MailAddress(message.To, message.ToName)
      : new MailAddress(message.To));
    mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlBody, null, MediaTypeNames.Text.Html));

    using var client = new SmtpClient(_options.Host, _options.Port)
    {
      EnableSsl = _options.UseTls,
      Timeout = 15_000,
      DeliveryMethod = SmtpDeliveryMethod.Network
    };

    if (!string.IsNullOrEmpty(_options.Username))
    {
      client.UseDefaultCredentials = false;
      client.Credentials = new NetworkCredential(_options.Username, _options.Password);
    }

    // SmtpClient has no cancellation token: a cancelled consume only stops waiting.
    await client.SendMailAsync(mail, ct);
  }
}
