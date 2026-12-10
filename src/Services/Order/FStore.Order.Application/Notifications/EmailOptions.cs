using System.Net.Mail;

namespace FStore.Order.Application.Notifications;

/// <summary>Section <c>Email</c>. When <see cref="Enabled"/> is false, messages are only written to the log.</summary>
public sealed class EmailOptions
{
  public const string SectionName = "Email";

  public bool Enabled { get; set; }
  public string Host { get; set; } = string.Empty;
  public int Port { get; set; } = 587;
  public string Username { get; set; } = string.Empty;
  public string Password { get; set; } = string.Empty;
  public string From { get; set; } = string.Empty;
  public bool UseTls { get; set; } = true;

  public static bool IsValid(EmailOptions o)
    => (o.UseTls || (string.IsNullOrEmpty(o.Username) && string.IsNullOrEmpty(o.Password)))
       && (!o.Enabled
           || (!string.IsNullOrWhiteSpace(o.Host)
               && o.Port is >= 1 and <= 65535
               && MailAddress.TryCreate(o.From, out _)
               // A username needs a password, and the other way round.
               && string.IsNullOrEmpty(o.Username) == string.IsNullOrEmpty(o.Password)));

  public const string InvalidMessage =
    "Email:Host, a valid Email:Port (1-65535) and a valid Email:From address are required when Email:Enabled is true, " +
    "Email:Username and Email:Password must be set together, and SMTP credentials require Email:UseTls=true " +
    "(an external encrypted tunnel is not a substitute).";
}
