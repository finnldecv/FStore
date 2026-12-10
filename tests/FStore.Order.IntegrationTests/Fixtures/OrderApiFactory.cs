using FStore.Order.Infrastructure.Data;
using FStore.Order.IntegrationTests.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Respawn;
using Respawn.Graph;
using Testcontainers.MsSql;

namespace FStore.Order.IntegrationTests.Fixtures;

public class OrderApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _dbContainer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .WithPassword("FStore_Test_2024!")
        .Build();

    private Respawner? _respawner;


    public async Task InitializeAsync() => await _dbContainer.StartAsync();

    public new async Task DisposeAsync()
    {
        await _dbContainer.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SigningKeyBase64"] = TestTokens.SigningKeyBase64,
                ["Jwt:Issuer"] = TestTokens.Issuer,
                ["Jwt:Audience"] = TestTokens.Audience
            });
        });

        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddConsole();
            logging.SetMinimumLevel(LogLevel.Warning);
        });

        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<OrderDbContext>));
            if (descriptor != null) services.Remove(descriptor);

            services.AddDbContext<OrderDbContext>(options =>
                options.UseSqlServer(_dbContainer.GetConnectionString()));
        });
    }

    /// <summary>An HTTP client that sends a real, signed bearer token for <paramref name="userId"/>.</summary>
    public HttpClient CreateClientFor(Guid userId, params string[] roles)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TestTokens.Create(userId, roles));
        return client;
    }

    public async Task ResetDatabaseAsync()
    {
        if (_respawner is null)
        {
            // Starting the host runs the migrations. Respawn must see the tables, or it would reset nothing.
            _ = Services;
            using var conn = new SqlConnection(_dbContainer.GetConnectionString());
            await conn.OpenAsync();
            _respawner = await Respawner.CreateAsync(conn, new RespawnerOptions
            {
                DbAdapter = DbAdapter.SqlServer,
                TablesToIgnore = new Table[] { "__EFMigrationsHistory" }
            });
        }

        // The outbox delivery service polls in the background and can deadlock with the reset (SQL error 1205).
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var connection = new SqlConnection(_dbContainer.GetConnectionString());
                await connection.OpenAsync();
                await _respawner.ResetAsync(connection);
                return;
            }
            catch (SqlException ex) when (ex.Number == 1205 && attempt < 5)
            {
                await Task.Delay(100 * attempt);
            }
        }
    }
}