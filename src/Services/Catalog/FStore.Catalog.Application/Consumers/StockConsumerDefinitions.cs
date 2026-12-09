using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace FStore.Catalog.Application.Consumers;

// Minimal retry until the shared Phase 3 policy: optimistic-concurrency conflicts on stock
// resolve themselves on a retry. A message that still fails goes to the _error queue.
public class OrderCreatedConsumerDefinition : ConsumerDefinition<OrderCreatedConsumer>
{
  protected override void ConfigureConsumer(
    IReceiveEndpointConfigurator endpointConfigurator,
    IConsumerConfigurator<OrderCreatedConsumer> consumerConfigurator,
    IRegistrationContext context)
  {
    endpointConfigurator.UseMessageRetry(r =>
    {
      r.Handle<DbUpdateConcurrencyException>();
      r.Intervals(100, 500, 1000, 2000);
    });
  }
}

public class OrderCancelledConsumerDefinition : ConsumerDefinition<OrderCancelledConsumer>
{
  protected override void ConfigureConsumer(
    IReceiveEndpointConfigurator endpointConfigurator,
    IConsumerConfigurator<OrderCancelledConsumer> consumerConfigurator,
    IRegistrationContext context)
  {
    endpointConfigurator.UseMessageRetry(r =>
    {
      r.Handle<DbUpdateConcurrencyException>();
      r.Intervals(100, 500, 1000, 2000);
    });
  }
}
