using FStore.Basket.Api;
using FStore.Common.Database;
using FStore.Common.Health;
using FStore.Common.Observability;
using FStore.Basket.Application;
using FStore.Basket.Application.Consumers;
using FStore.Basket.Infrastructure;
using FStore.Common.Auth;
using FStore.Common.Middleware;
using FStore.EventBus;
using FStore.EventBus.Events;

var builder = WebApplication.CreateBuilder(args);

builder.AddFStoreObservability("basket-api");
builder.Services.AddFStoreDatabaseOptions(builder.Configuration);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddFStoreJwtAuth(builder.Configuration);

builder.Services.AddApplication();
builder.Services.AddBasketCheckoutOptions(builder.Configuration);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<IEventBus, MassTransitEventBus>();

builder.Services.AddFStoreMessaging(
  builder.Configuration,
  builder.Environment,
  "basket",
  typeof(FStore.Basket.Application.DependencyInjection).Assembly);

builder.Services.AddFStoreHealthChecks().AddFStoreRedisCheck();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
  app.MapOpenApi();
}

//app.UseHttpsRedirection();
app.UseFStoreRequestLogging();
app.UseMiddleware<ExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFStoreHealth();

app.Run();