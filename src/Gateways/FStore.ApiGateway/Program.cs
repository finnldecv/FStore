using FStore.Common.Health;
using FStore.Common.Observability;
using System.Net;
using System.Threading.RateLimiting;
using FStore.ApiGateway;
using FStore.Common.Auth;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddFStoreObservability("apigateway");

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

builder.Services.AddFStoreJwtAuth(builder.Configuration);

builder.Services
  .AddOptions<RateLimitOptions>()
  .Bind(builder.Configuration.GetSection(RateLimitOptions.SectionName))
  .Validate(o => o.AuthPerMinute > 0 && o.RefreshPerMinute > 0 && o.GlobalPerMinute > 0,
    "RateLimiting limits must be positive.")
  .ValidateOnStart();

var forwarded = builder.Configuration.GetSection(ForwardedHeadersSettings.SectionName).Get<ForwardedHeadersSettings>()
  ?? new ForwardedHeadersSettings();
// Empty entries come from unset compose variables.
forwarded.KnownProxies = forwarded.KnownProxies.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
forwarded.KnownNetworks = forwarded.KnownNetworks.Where(n => !string.IsNullOrWhiteSpace(n)).ToArray();
var trustForwardedHeaders = forwarded.KnownProxies.Length > 0 || forwarded.KnownNetworks.Length > 0;

if (trustForwardedHeaders)
{
  builder.Services.Configure<ForwardedHeadersOptions>(options =>
  {
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Only the listed proxies may set the client address. With the defaults cleared and nothing listed,
    // anyone could spoof their IP and dodge the rate limit.
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
    foreach (var proxy in forwarded.KnownProxies)
      options.KnownProxies.Add(IPAddress.Parse(proxy));
    foreach (var network in forwarded.KnownNetworks)
    {
      var parts = network.Split('/');
      options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse(parts[0]), int.Parse(parts[1])));
    }
  });
}

builder.Services.AddRateLimiter(options =>
{
  options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

  options.OnRejected = async (context, cancellationToken) =>
  {
    var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value)
      ? (int)Math.Ceiling(value.TotalSeconds)
      : 60;
    context.HttpContext.Response.Headers.RetryAfter = retryAfter.ToString();
    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
    await context.HttpContext.Response.WriteAsJsonAsync(new
    {
      status = 429,
      title = "Too Many Requests",
      detail = "Too many requests. Please try again later.",
      error = "Too many requests. Please try again later."
    }, cancellationToken);
  };

  // A single global limiter picks the bucket by path: the auth endpoints are strict, everything else is loose.
  // Buckets are per client IP, and per endpoint for login and register.
  options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
  {
    var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
    var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    var path = context.Request.Path.Value?.TrimEnd('/').ToLowerInvariant() ?? string.Empty;

    var (name, permits) = path switch
    {
      "/identity/api/auth/login" => ("login", limits.AuthPerMinute),
      "/identity/api/auth/register" => ("register", limits.AuthPerMinute),
      "/identity/api/auth/refresh" => ("refresh", limits.RefreshPerMinute),
      _ => ("global", limits.GlobalPerMinute)
    };

    // CORS preflights are answered before this runs, and are not counted.
    return RateLimitPartition.GetFixedWindowLimiter($"{name}:{ip}", _ => new FixedWindowRateLimiterOptions
    {
      PermitLimit = permits,
      Window = TimeSpan.FromMinutes(1),
      QueueLimit = 0,
      AutoReplenishment = true
    });
  });
});

// Development and Testing may run with an empty list (Development carries the localhost origins in appsettings).
var corsMayBeEmpty = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
builder.Services
  .AddOptions<CorsOptions>()
  .Bind(builder.Configuration.GetSection(CorsOptions.SectionName))
  .Validate(o => CorsOptions.Validate(o, corsMayBeEmpty) is null,
    "Cors:AllowedOrigins is empty or has an invalid entry. Set CORS_ALLOWED_ORIGINS to absolute http(s) origins " +
    "without a path or trailing slash, separated by commas (for example https://app.example.com).")
  .ValidateOnStart();

builder.Services.AddCors();
builder.Services
  .AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
  .Configure<IOptions<FStore.ApiGateway.CorsOptions>>((cors, own) =>
  {
    cors.AddPolicy("Frontend", policy =>
    {
      policy.WithOrigins(own.Value.Origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .WithExposedHeaders("Retry-After");
    });
  });

// Liveness only: the gateway has no dependency of its own to probe.
builder.Services.AddFStoreHealthChecks();

var app = builder.Build();

if (trustForwardedHeaders)
  app.UseForwardedHeaders();

app.UseFStoreRequestLogging();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapFStoreHealth();
app.MapReverseProxy();
app.Run();
