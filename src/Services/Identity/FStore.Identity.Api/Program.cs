using FStore.Common.Database;
using FStore.Common.Health;
using FStore.Common.Observability;
using FStore.Identity.Domain.Entities;
using FStore.Common.Auth;
using FStore.Identity.Infrastructure;
using FStore.Identity.Infrastructure.Data;
using FStore.Identity.Infrastructure.Services;
using FStore.Identity.Application;
using Microsoft.AspNetCore.Identity;
using FStore.Common.Middleware;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using FStore.Identity.Domain.Constants;

var builder = WebApplication.CreateBuilder(args);

builder.AddFStoreObservability("identity-api");
builder.Services.AddFStoreDatabaseOptions(builder.Configuration);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

builder.Services.AddDataProtection()
  .PersistKeysToDbContext<IdentityDbContext>();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddFStoreJwtAuth(builder.Configuration);
builder.Services.AddRefreshTokenCleanup(builder.Configuration, builder.Environment);


builder.Services.AddIdentityCore<ApplicationUser>()
  .AddRoles<IdentityRole>()
  .AddEntityFrameworkStores<IdentityDbContext>()
  .AddDefaultTokenProviders()
  .AddSignInManager();

builder.Services.AddFStoreHealthChecks().AddFStoreDbCheck<IdentityDbContext>();

var app = builder.Build();

await app.MigrateIfEnabledAsync<IdentityDbContext>();

using (var scope = app.Services.CreateScope())
{
  var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
  var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

  var roles = new[]
  {
    UserRoles.Customer,
    UserRoles.Admin
  };

  foreach (var role in roles)
  {
    if (!await roleManager.RoleExistsAsync(role))
    {
      await roleManager.CreateAsync(new IdentityRole(role));
    }
  }

  var adminEmail = builder.Configuration["AdminSettings:Email"];
  var adminPassword = builder.Configuration["AdminSettings:Password"];

  var hasAdminSettings = !string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword);

  // Test hosts that don't configure an admin simply don't get one. Everywhere else it is required.
  if (!hasAdminSettings && !app.Environment.IsEnvironment("Testing"))
  {
    throw new InvalidOperationException(
      "AdminSettings:Email and AdminSettings:Password are required. " +
      "Set them with 'dotnet user-secrets' locally or the ADMIN_EMAIL / ADMIN_PASSWORD variables in .env.");
  }

  // Only creates the admin when it doesn't exist. It never changes an existing admin's password.
  var adminUser = hasAdminSettings ? await userManager.FindByEmailAsync(adminEmail!) : null;
  if (hasAdminSettings && adminUser == null)
  {
    var newAdmin = new ApplicationUser { UserName = adminEmail, Email = adminEmail, FirstName = "System", LastName = "Admin" };
    var created = await userManager.CreateAsync(newAdmin, adminPassword!);
    if (!created.Succeeded)
    {
      throw new InvalidOperationException(
        "Could not create the admin user: " + string.Join(", ", created.Errors.Select(e => e.Description)));
    }
    await userManager.AddToRoleAsync(newAdmin, UserRoles.Admin);
  }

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
}