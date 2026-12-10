using AwesomeAssertions;
using FStore.Basket.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FStore.Basket.UnitTests.Features.Basket;

public class BasketCheckoutOptionsTests
{
  private static IServiceProvider Build(string? seconds)
  {
    var values = new Dictionary<string, string?>();
    if (seconds is not null) values["BasketCheckout:PublishTimeoutSeconds"] = seconds;
    var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    return new ServiceCollection().AddBasketCheckoutOptions(config).BuildServiceProvider();
  }

  [Fact]
  public void DefaultsToFiveSeconds() =>
    Build(null).GetRequiredService<IOptions<BasketCheckoutOptions>>().Value.PublishTimeoutSeconds.Should().Be(5);

  [Theory]
  [InlineData("1")]
  [InlineData("60")]
  public void AcceptsTheBounds(string value) =>
    Build(value).GetRequiredService<IOptions<BasketCheckoutOptions>>().Value.PublishTimeoutSeconds.Should().Be(int.Parse(value));

  [Theory]
  [InlineData("0")]
  [InlineData("61")]
  [InlineData("-1")]
  public void RejectsOutOfRange(string value)
  {
    var options = Build(value).GetRequiredService<IOptions<BasketCheckoutOptions>>();

    var act = () => options.Value;

    act.Should().Throw<OptionsValidationException>();
  }
}
