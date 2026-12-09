using AwesomeAssertions;
using FStore.Common.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FStore.Common.UnitTests.Database;

public class DatabaseOptionsTests
{
  private static DatabaseOptions Resolve(string? value)
  {
    var config = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?> { ["Database:MigrateOnStartup"] = value })
      .Build();
    var services = new ServiceCollection();
    services.AddFStoreDatabaseOptions(config);
    using var provider = services.BuildServiceProvider();
    return provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
  }

  [Fact]
  public void MigratesByDefault() => Resolve(null).MigrateOnStartup.Should().BeTrue();

  [Theory]
  [InlineData("true", true)]
  [InlineData("false", false)]
  [InlineData("False", false)]
  public void ReadsTheFlag(string raw, bool expected) => Resolve(raw).MigrateOnStartup.Should().Be(expected);

  [Theory]
  [InlineData("maybe")]
  [InlineData("0")]
  public void ANonBooleanValueFailsValidation(string raw)
  {
    var act = () => Resolve(raw);

    act.Should().Throw<Exception>().WithMessage("*Database:MigrateOnStartup*");
  }
}
