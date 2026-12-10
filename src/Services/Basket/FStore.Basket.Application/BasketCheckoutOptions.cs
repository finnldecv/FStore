using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Basket.Application;

/// <summary>Checkout behaviour, from the <c>BasketCheckout</c> section.</summary>
public sealed class BasketCheckoutOptions
{
  public const string SectionName = "BasketCheckout";

  /// <summary>How long a checkout waits for the broker to accept the event before answering 503. 1 to 60.</summary>
  public int PublishTimeoutSeconds { get; set; } = 5;

  public static bool IsValid(BasketCheckoutOptions o) => o.PublishTimeoutSeconds is >= 1 and <= 60;
}

public static class BasketCheckoutOptionsExtensions
{
  public static IServiceCollection AddBasketCheckoutOptions(this IServiceCollection services, IConfiguration configuration)
  {
    services.AddOptions<BasketCheckoutOptions>()
      .Configure(o =>
      {
        if (int.TryParse(configuration[$"{BasketCheckoutOptions.SectionName}:{nameof(BasketCheckoutOptions.PublishTimeoutSeconds)}"], out var seconds))
          o.PublishTimeoutSeconds = seconds;
      })
      .Validate(BasketCheckoutOptions.IsValid, "BasketCheckout:PublishTimeoutSeconds must be between 1 and 60.")
      .ValidateOnStart();
    return services;
  }
}
