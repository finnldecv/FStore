using FStore.Common.Database;
using FStore.Common.Health;
using FStore.Common.Observability;
using FStore.Catalog.Application;
using FStore.Catalog.Infrastructure;
using FStore.Catalog.Infrastructure.Data;
using FStore.Catalog.Infrastructure.Data.Seed;
using FStore.Catalog.Application.Features.Products.Commands;
using FStore.Common.Auth;
using FStore.Common.Middleware;
using FStore.EventBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddFStoreObservability("catalog-api");
builder.Services.AddFStoreDatabaseOptions(builder.Configuration);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

builder.Services.AddApplication();
builder.Services.AddProductImageOptions(builder.Configuration);
builder.Services.AddDemoSeedOptions(builder.Configuration);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<IEventBus, MassTransitEventBus>();

builder.Services.AddFStoreMessaging(
  builder.Configuration,
  builder.Environment,
  "catalog",
  typeof(FStore.Catalog.Application.DependencyInjection).Assembly,
  x => x.AddFStoreOutbox<CatalogDbContext>());

builder.Services.AddFStoreJwtAuth(builder.Configuration);

builder.Services.AddFStoreHealthChecks().AddFStoreDbCheck<CatalogDbContext>();

var app = builder.Build();

await app.MigrateIfEnabledAsync<CatalogDbContext>();

// Opt-in demo catalogue (Seed:DemoData:Enabled). Refuses to run in Production; skips a catalogue that already has data.
{
  var seedOptions = app.Services.GetRequiredService<IOptions<DemoSeedOptions>>().Value;
  DemoDataSeeder.EnsureAllowed(seedOptions, app.Environment.IsProduction());
  using var seedScope = app.Services.CreateScope();
  await DemoDataSeeder.SeedAsync(
    seedScope.ServiceProvider.GetRequiredService<CatalogDbContext>(),
    seedOptions,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("FStore.Catalog.DemoSeed"));
}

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