using FStore.Order.Application.Notifications;
using Microsoft.Extensions.Options;

namespace FStore.Order.Api.Extensions;

public static class EmailServiceCollectionExtensions
{
  /// <summary>
  /// Order emails: typed <see cref="EmailOptions"/> (validated on start), the SMTP or logging sender, the Identity
  /// contact lookup (<c>Services:Identity:BaseUrl</c>) and the notifier the email consumers use.
  /// </summary>
  public static IServiceCollection AddOrderEmail(
    this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
  {
    services.AddOptions<EmailOptions>()
      .Bind(configuration.GetSection(EmailOptions.SectionName))
      .Validate(EmailOptions.IsValid, EmailOptions.InvalidMessage)
      .ValidateOnStart();

    services.AddSingleton<LoggingEmailSender>();
    services.AddSingleton<SmtpEmailSender>();
    services.AddSingleton<IEmailSender>(sp =>
      sp.GetRequiredService<IOptions<EmailOptions>>().Value.Enabled
        ? sp.GetRequiredService<SmtpEmailSender>()
        : sp.GetRequiredService<LoggingEmailSender>());

    var identityBaseUrl = configuration["Services:Identity:BaseUrl"];
    if (string.IsNullOrWhiteSpace(identityBaseUrl))
    {
      // Tests have no Identity. Everywhere else a missing address would only show up at the first email.
      if (!environment.IsEnvironment("Testing"))
        throw new InvalidOperationException("Services:Identity:BaseUrl is required (for example https://identity.example.com:8443).");
      identityBaseUrl = "http://identity.invalid";
    }
    if (!Uri.TryCreate(identityBaseUrl, UriKind.Absolute, out var identityUri))
      throw new InvalidOperationException("Services:Identity:BaseUrl must be an absolute URL.");
    if (identityUri.Scheme != Uri.UriSchemeHttps
        && !(environment.IsEnvironment("Testing") && identityUri.Scheme == Uri.UriSchemeHttp))
      throw new InvalidOperationException("Services:Identity:BaseUrl must use HTTPS outside Testing.");

    services.AddHttpClient<IUserDirectory, IdentityUserDirectory>(client =>
    {
      client.BaseAddress = new Uri(identityUri.ToString().TrimEnd('/') + "/");
      client.Timeout = TimeSpan.FromSeconds(3);
    });

    services.AddScoped<OrderEmailNotifier>();
    return services;
  }
}
