using System.Collections.Concurrent;
using AwesomeAssertions;
using FStore.Common.Exceptions;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FStore.EventBus.UnitTests;

public record Ping(Guid Id, int FailTimes, bool NotFound = false);

public static class Probe
{
  public static readonly ConcurrentDictionary<Guid, int> Attempts = new();
  public static readonly ConcurrentDictionary<Guid, TaskCompletionSource<string>> Outcome = new();

  public static TaskCompletionSource<string> For(Guid id) =>
    Outcome.GetOrAdd(id, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
}

public class PingConsumer : IConsumer<Ping>
{
  public Task Consume(ConsumeContext<Ping> context)
  {
    var m = context.Message;
    var attempt = Probe.Attempts.AddOrUpdate(m.Id, 1, (_, n) => n + 1);
    if (m.NotFound) throw new NotFoundException("Thing", m.Id);
    if (attempt <= m.FailTimes) throw new InvalidOperationException("transient");
    Probe.For(m.Id).TrySetResult("consumed");
    return Task.CompletedTask;
  }
}

public class PingFaultConsumer : IConsumer<Fault<Ping>>
{
  public Task Consume(ConsumeContext<Fault<Ping>> context)
  {
    Probe.For(context.Message.Message.Id).TrySetResult("faulted");
    return Task.CompletedTask;
  }
}

public class MessagingTests
{
  private static IHostEnvironment Env(string name = "Testing")
  {
    var env = Substitute.For<IHostEnvironment>();
    env.EnvironmentName.Returns(name);
    return env;
  }

  private static IConfiguration Config(string? rabbit = null) =>
    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:RabbitMq"] = rabbit
    }).Build();

  private static ServiceCollection Services() => new();

  [Fact]
  public void AssemblyWithoutConsumersThrows()
  {
    var act = () => Services().AddFStoreMessaging(Config(), Env(), "x", typeof(IEventBus).Assembly);

    act.Should().Throw<InvalidOperationException>().WithMessage("*No MassTransit consumers*");
  }

  [Fact]
  public void FindsTheConsumersOfAKnownAssembly()
  {
    var found = MassTransitExtensions.FindConsumers(typeof(PingConsumer).Assembly);

    found.Should().BeEquivalentTo(new[] { typeof(PingConsumer), typeof(PingFaultConsumer) });
  }

  [Fact]
  public void RegistersConsumersInTheContainer()
  {
    var services = Services();
    services.AddFStoreMessaging(Config(), Env(), "test", typeof(PingConsumer).Assembly);
    using var provider = services.BuildServiceProvider();

    using var scope = provider.CreateScope();
    scope.ServiceProvider.GetRequiredService<PingConsumer>().Should().NotBeNull();
    scope.ServiceProvider.GetRequiredService<PingFaultConsumer>().Should().NotBeNull();
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("not a uri")]
  [InlineData("amqp://")]
  public void MissingOrInvalidRabbitMqSettingsFailValidation(string? connection)
  {
    var services = Services();
    services.AddFStoreMessaging(Config(connection), Env("Production"), "test", typeof(PingConsumer).Assembly);
    using var provider = services.BuildServiceProvider();

    var act = () => provider.GetRequiredService<IOptions<RabbitMqOptions>>().Value;

    act.Should().Throw<OptionsValidationException>().WithMessage("*ConnectionStrings:RabbitMq*");
  }

  [Fact]
  public void ValidRabbitMqSettingsPass()
  {
    var services = Services();
    services.AddFStoreMessaging(Config("amqp://u:p@rabbitmq:5672"), Env("Production"), "test", typeof(PingConsumer).Assembly);
    using var provider = services.BuildServiceProvider();

    provider.GetRequiredService<IOptions<RabbitMqOptions>>().Value.ConnectionString
      .Should().Be("amqp://u:p@rabbitmq:5672");
  }

  private static async Task<(ServiceProvider provider, IBusControl bus)> StartBusAsync()
  {
    var services = Services();
    services.AddLogging();
    services.AddFStoreMessaging(Config(), Env(), "test", typeof(PingConsumer).Assembly);
    var provider = services.BuildServiceProvider();
    var bus = provider.GetRequiredService<IBusControl>();
    await bus.StartAsync(new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);
    return (provider, bus);
  }

  private static async Task<string> RunAsync(Ping ping)
  {
    var (provider, bus) = await StartBusAsync();
    try
    {
      await bus.Publish(ping);
      return await Probe.For(ping.Id).Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
    finally
    {
      await bus.StopAsync();
      await provider.DisposeAsync();
    }
  }

  [Fact]
  public async Task TransientFailureIsRetriedThenSucceeds()
  {
    var ping = new Ping(Guid.NewGuid(), FailTimes: 2);

    (await RunAsync(ping)).Should().Be("consumed");
    Probe.Attempts[ping.Id].Should().Be(3);
  }

  [Fact]
  public async Task AlwaysFailingConsumerIsRetriedFiveTimesThenFaulted()
  {
    var ping = new Ping(Guid.NewGuid(), FailTimes: int.MaxValue);

    (await RunAsync(ping)).Should().Be("faulted");
    Probe.Attempts[ping.Id].Should().Be(5);
  }

  [Fact]
  public async Task ErrorsThatCanNeverSucceedAreNotRetried()
  {
    var ping = new Ping(Guid.NewGuid(), FailTimes: 0, NotFound: true);

    (await RunAsync(ping)).Should().Be("faulted");
    Probe.Attempts[ping.Id].Should().Be(1);
  }
}
