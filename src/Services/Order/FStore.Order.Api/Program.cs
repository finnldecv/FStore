using FStore.Common.Auth;
using FStore.Common.Middleware;
using FStore.EventBus;
using FStore.Order.Application;
using FStore.Order.Infrastructure;
using FStore.Order.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

builder.Services.AddFStoreJwtAuth(builder.Configuration);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IEventBus, MassTransitEventBus>();

builder.Services.AddMassTransit(x =>
{
  x.AddConsumers(typeof(FStore.Order.Application.DependencyInjection).Assembly);
  // Prefix queue names per service: two services consuming the same event must not share a queue.
  x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("order", false));

  if (builder.Environment.IsEnvironment("Testing"))
  {
    x.UsingInMemory((context, cfg) => cfg.ConfigureEndpoints(context));
  }
  else
  {
    x.UsingRabbitMq((context, cfg) =>
    {
      var connectionString = builder.Configuration.GetConnectionString("RabbitMq");

      if (connectionString != null && connectionString.StartsWith("rabbitmq://"))
      {
        var uri = new Uri(connectionString);
        cfg.Host(uri);
      }
      else
      {
        cfg.Host(connectionString ?? "amqp://guest:guest@localhost:5672");
      }

      cfg.ConfigureEndpoints(context);
    });
  }
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
  var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
  await db.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
  app.MapOpenApi();
}

app.UseMiddleware<ExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();