using AwesomeAssertions;
using FStore.EventBus;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace FStore.Catalog.UnitTests.Consumers;

public class ConsumerRegistrationTests
{
  [Fact]
  public void EveryConsumerInTheApplicationAssemblyIsRegistered()
  {
    var assembly = typeof(FStore.Catalog.Application.DependencyInjection).Assembly;
    var env = Substitute.For<IHostEnvironment>();
    env.EnvironmentName.Returns("Testing");

    var services = new ServiceCollection();
    services.AddFStoreMessaging(new ConfigurationBuilder().Build(), env, "catalog", assembly);

    var consumers = assembly.GetTypes()
      .Where(t => t is { IsAbstract: false, IsInterface: false } && t.GetInterfaces()
        .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IConsumer<>)))
      .ToList();

    consumers.Should().NotBeEmpty();
    foreach (var consumer in consumers)
      services.Should().Contain(d => d.ServiceType == consumer, "{0} must be registered", consumer.Name);
  }
}
