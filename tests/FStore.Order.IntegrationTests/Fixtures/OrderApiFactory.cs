using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using FStore.Order.IntegrationTests.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
    public ConcurrentShipSaveBarrier ShipSaveBarrier { get; } = new();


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
                options.UseSqlServer(_dbContainer.GetConnectionString())
                    .AddInterceptors(ShipSaveBarrier));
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

public sealed class ConcurrentShipSaveBarrier : SaveChangesInterceptor
{
    private ShipSaveGate? _activeGate;

    public ShipSaveGate ArmForTwoSaves()
    {
        var gate = new ShipSaveGate(this);
        if (Interlocked.CompareExchange(ref _activeGate, gate, null) is not null)
            throw new InvalidOperationException("The concurrent ship save barrier is already armed.");

        return gate;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        var gate = Volatile.Read(ref _activeGate);
        if (gate is not null && IsShippingOrder(eventData.Context))
            await gate.ArriveAsync(cancellationToken);

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static bool IsShippingOrder(DbContext? context) =>
        context?.ChangeTracker.Entries<OrderEntity>().Any(entry =>
            entry.Property(nameof(OrderEntity.Status)).OriginalValue is OrderStatus.Paid &&
            entry.Property(nameof(OrderEntity.Status)).CurrentValue is OrderStatus.Shipped) == true;

    private void Disarm(ShipSaveGate gate) =>
        Interlocked.CompareExchange(ref _activeGate, null, gate);

    public sealed class ShipSaveGate : IDisposable
    {
        private readonly ConcurrentShipSaveBarrier _owner;
        private readonly TaskCompletionSource<bool> _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivalCount;

        internal ShipSaveGate(ConcurrentShipSaveBarrier owner) => _owner = owner;

        public Task BothArrived => _bothArrived.Task;

        internal async Task ArriveAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrivalCount) == 2)
                _bothArrived.TrySetResult(true);

            await _released.Task.WaitAsync(cancellationToken);
        }

        public void Release()
        {
            _owner.Disarm(this);
            _released.TrySetResult(true);
        }

        public void Dispose() => Release();
    }
}