using FStore.Common.Database;
using FStore.Common.Health;
using FStore.Common.Observability;
using FStore.Common.Auth;
using FStore.Common.Middleware;
using FStore.EventBus;
using FStore.Payment.Application;
using FStore.Payment.Infrastructure;
using FStore.Payment.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddFStoreObservability("payment-api");
builder.Services.AddFStoreDatabaseOptions(builder.Configuration);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddFStoreJwtAuth(builder.Configuration);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IEventBus, MassTransitEventBus>();
builder.Services.AddFStoreMessaging(
  builder.Configuration,
  builder.Environment,
  "payment",
  typeof(FStore.Payment.Application.DependencyInjection).Assembly,
  x => x.AddFStoreOutbox<PaymentDbContext>());

builder.Services.AddFStoreHealthChecks().AddFStoreDbCheck<PaymentDbContext>();

var app = builder.Build();

await app.MigrateIfEnabledAsync<PaymentDbContext>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
  app.MapOpenApi();
}

// app.UseHttpsRedirection();

app.UseFStoreRequestLogging();
app.UseMiddleware<ExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFStoreHealth();
app.Run();
