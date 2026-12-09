using FStore.Catalog.Application;
using FStore.Catalog.Infrastructure;
using FStore.Catalog.Infrastructure.Data;
using FStore.Common.Auth;
using FStore.Common.Middleware;
using FStore.EventBus;
using MassTransit;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

builder.Services.AddApplication();

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<IEventBus, MassTransitEventBus>();

builder.Services.AddMassTransit(x =>
{
  x.AddConsumers(typeof(FStore.Catalog.Application.DependencyInjection).Assembly);
  // Prefix queue names per service: two services consuming the same event must not share a queue.
  x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("catalog", false));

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

builder.Services.AddFStoreJwtAuth(builder.Configuration);

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
  var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
  await db.Database.MigrateAsync();
}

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