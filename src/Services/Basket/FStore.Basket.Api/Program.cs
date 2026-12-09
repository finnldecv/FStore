using FStore.Basket.Application;
using FStore.Basket.Application.Consumers;
using FStore.Basket.Infrastructure;
using FStore.Common.Auth;
using FStore.Common.Middleware;
using FStore.EventBus;
using FStore.EventBus.Events;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddFStoreJwtAuth(builder.Configuration);

builder.Services.AddApplication();

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<IEventBus, MassTransitEventBus>();

builder.Services.AddMassTransit(x =>
{
  x.AddConsumers(typeof(FStore.Basket.Application.DependencyInjection).Assembly);
  // Prefix queue names per service: two services consuming the same event must not share a queue.
  x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("basket", false));

  if (builder.Environment.IsEnvironment("Testing") ||
  Environment.GetEnvironmentVariable("USE_IN_MEMORY_MASSTRANSIT") == "true")
  {
    x.UsingInMemory((context, cfg) =>
    {
      cfg.ConfigureEndpoints(context);
    });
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

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
  app.MapOpenApi();
}

//app.UseHttpsRedirection();
app.UseMiddleware<ExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();