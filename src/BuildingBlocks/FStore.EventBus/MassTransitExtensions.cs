using System.Reflection;
using FStore.Common.Exceptions;
using FluentValidation;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FStore.EventBus;

public static class MassTransitExtensions
{
  /// <summary>
  /// Registers MassTransit for a service: consumers from <paramref name="consumersAssembly"/>, a per-service
  /// kebab-case queue prefix, RabbitMQ (or the in-memory transport in Testing) and the shared retry policy.
  /// Fails at startup when no consumers are found or the RabbitMQ settings are missing.
  /// </summary>
  /// <param name="serviceName">Queue prefix (for example "order" gives "order-stock-reserved").</param>
  /// <param name="configureOutbox">Lets a service add its own <c>AddEntityFrameworkOutbox&lt;TDbContext&gt;</c>.</param>
  /// <param name="configureRetry">Replaces the default retry policy; pass <c>null</c> to keep it.</param>
  public static IServiceCollection AddFStoreMessaging(
    this IServiceCollection services,
    IConfiguration config,
    IHostEnvironment env,
    string serviceName,
    Assembly consumersAssembly,
    Action<IBusRegistrationConfigurator>? configureOutbox = null,
    Action<IRetryConfigurator>? configureRetry = null)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
    ArgumentNullException.ThrowIfNull(consumersAssembly);

    var consumerTypes = FindConsumers(consumersAssembly);
    if (consumerTypes.Count == 0)
    {
      throw new InvalidOperationException(
        $"No MassTransit consumers were found in assembly '{consumersAssembly.GetName().Name}'. " +
        "Pass the service's Application assembly to AddFStoreMessaging.");
    }

    var inMemory = env.IsEnvironment("Testing")
      || Environment.GetEnvironmentVariable("USE_IN_MEMORY_MASSTRANSIT") == "true";

    if (!inMemory)
    {
      services.AddOptions<RabbitMqOptions>()
        .Configure(o => o.ConnectionString = config.GetConnectionString("RabbitMq") ?? string.Empty)
        .Validate(RabbitMqOptions.IsValid,
          "ConnectionStrings:RabbitMq must be an absolute amqp://user:password@host:port URI.")
        .ValidateOnStart();
    }

    services.AddHostedService(sp => new ConsumerRegistrationLogger(
      sp.GetRequiredService<ILoggerFactory>().CreateLogger("FStore.EventBus"),
      serviceName, consumerTypes));

    services.AddMassTransit(x =>
    {
      x.AddConsumers(consumersAssembly);
      // Prefix queue names per service: two services consuming the same event must not share a queue.
      x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(serviceName, false));

      // Registered before the outbox callback so retry wraps the inbox/outbox filter.
      x.AddConfigureEndpointsCallback((_, _, cfg) => cfg.UseMessageRetry(r =>
      {
        if (configureRetry is null) DefaultRetry(r);
        else configureRetry(r);
      }));

      configureOutbox?.Invoke(x);

      if (inMemory)
      {
        x.UsingInMemory((context, cfg) => cfg.ConfigureEndpoints(context));
      }
      else
      {
        x.UsingRabbitMq((context, cfg) =>
        {
          var options = context.GetRequiredService<IOptions<RabbitMqOptions>>().Value;
          cfg.Host(new Uri(options.ConnectionString));
          cfg.ConfigureEndpoints(context);
        });
      }
    });

    return services;
  }

  /// <summary>5 attempts in total (the first try plus 4 retries), exponential from 200 ms to 5 s. Errors that can never succeed go straight to _error.</summary>
  public static void DefaultRetry(IRetryConfigurator r)
  {
    r.Exponential(4, TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200));
    r.Ignore<ValidationException>();
    r.Ignore<NotFoundException>();
    r.Ignore<ConflictException>();
    r.Ignore<AppException>();
    r.Ignore<UnauthorizedException>();
  }

  public static List<Type> FindConsumers(Assembly assembly) =>
    assembly.GetTypes()
      .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IConsumer)))
      .ToList();

  private sealed class ConsumerRegistrationLogger(ILogger logger, string service, List<Type> consumers) : IHostedService
  {
    public Task StartAsync(CancellationToken cancellationToken)
    {
      logger.LogInformation("{Service}: {Count} message consumers registered: {Consumers}",
        service, consumers.Count, string.Join(", ", consumers.Select(c => c.Name)));
      return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
  }
}

public static class OutboxExtensions
{
  /// <summary>How long delivered inbox/outbox rows are kept before the cleanup service removes them.</summary>
  public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

  /// <summary>
  /// SQL Server transactional outbox for <typeparamref name="TDbContext"/>: events published through
  /// <c>IEventBus</c> are stored with the business change, and consumers deduplicate by MessageId (inbox).
  /// Pass this as <c>configureOutbox</c> to <see cref="MassTransitExtensions.AddFStoreMessaging"/>.
  /// </summary>
  public static void AddFStoreOutbox<TDbContext>(this IBusRegistrationConfigurator x)
    where TDbContext : Microsoft.EntityFrameworkCore.DbContext
  {
    x.AddEntityFrameworkOutbox<TDbContext>(o =>
    {
      o.UseSqlServer();
      o.UseBusOutbox();
      o.DuplicateDetectionWindow = Retention;
    });

    x.AddConfigureEndpointsCallback((context, _, cfg) => cfg.UseEntityFrameworkOutbox<TDbContext>(context));
  }
}
