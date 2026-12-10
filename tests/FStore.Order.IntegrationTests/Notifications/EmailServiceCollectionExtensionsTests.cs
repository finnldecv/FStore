using AwesomeAssertions;
using FStore.Order.Api.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FStore.Order.IntegrationTests.Notifications;

public class EmailServiceCollectionExtensionsTests
{
  [Fact]
  public void ProductionRejectsAnHttpIdentityBaseUrl()
  {
    var services = new ServiceCollection();
    var act = () => services.AddOrderEmail(Configuration("http://identity-api:8080"), Environment("Production"));

    act.Should().Throw<InvalidOperationException>().WithMessage("*HTTPS*");
  }

  [Fact]
  public void ProductionAcceptsAnHttpsIdentityBaseUrl()
  {
    var services = new ServiceCollection();

    services.AddOrderEmail(Configuration("https://identity.example.test:8443"), Environment("Production"));
  }

  [Fact]
  public void TestingAllowsAnHttpIdentityBaseUrl()
  {
    var services = new ServiceCollection();

    services.AddOrderEmail(Configuration("http://identity.invalid"), Environment("Testing"));
  }

  private static IConfiguration Configuration(string identityBaseUrl) =>
    new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["Services:Identity:BaseUrl"] = identityBaseUrl
      })
      .Build();

  private static IHostEnvironment Environment(string environmentName) => new TestHostEnvironment
  {
    EnvironmentName = environmentName
  };

  private sealed class TestHostEnvironment : IHostEnvironment
  {
    public string EnvironmentName { get; set; } = string.Empty;
    public string ApplicationName { get; set; } = "FStore.Order.IntegrationTests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
  }
}
