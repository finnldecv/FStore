using FStore.Common.Database;
using FStore.Common.Health;
using FStore.Common.Observability;
using FStore.Common.Auth;
using FStore.Common.Middleware;
using FStore.EventBus;
using FStore.Order.Api.Extensions;
using FStore.Order.Application;
using FStore.Order.Infrastructure;
using FStore.Order.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddFStoreObservability("order-api");
builder.Services.AddFStoreDatabaseOptions(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

builder.Services.AddFStoreJwtAuth(builder.Configuration);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IEventBus, MassTransitEventBus>();
builder.Services.AddOrderEmail(builder.Configuration, builder.Environment);

builder.Services.AddFStoreMessaging(
  builder.Configuration,
  builder.Environment,
  "order",
  typeof(FStore.Order.Application.DependencyInjection).Assembly,
  x => x.AddFStoreOutbox<OrderDbContext>());

builder.Services.AddFStoreHealthChecks().AddFStoreDbCheck<OrderDbContext>();

var app = builder.Build();

await app.MigrateIfEnabledAsync<OrderDbContext>();

if (app.Environment.IsDevelopment())
{
  app.MapOpenApi();
}

app.UseFStoreRequestLogging();
app.UseMiddleware<ExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFStoreHealth();
app.Run();