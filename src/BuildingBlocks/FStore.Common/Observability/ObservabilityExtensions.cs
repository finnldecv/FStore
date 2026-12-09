using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace FStore.Common.Observability;

public static class ObservabilityExtensions
{
  /// <summary>
  /// Structured logging (Serilog, JSON outside Development) and tracing (OpenTelemetry).
  /// Traces are exported over OTLP only when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set; without it nothing is exported
  /// and the service starts as usual. Never log tokens, passwords or full payment data.
  /// </summary>
  public static WebApplicationBuilder AddFStoreObservability(this WebApplicationBuilder builder, string serviceName)
  {
    builder.Host.UseSerilog((context, _, logger) =>
    {
      logger
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
        .MinimumLevel.Override("System.Net.Http", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .Enrich.With<TraceEnricher>()
        .Enrich.WithProperty("Service", serviceName);

      if (context.HostingEnvironment.IsDevelopment())
      {
        logger.WriteTo.Console(outputTemplate:
          "[{Timestamp:HH:mm:ss} {Level:u3}] {Service} {TraceId} {SourceContext}: {Message:lj}{NewLine}{Exception}");
      }
      else
      {
        logger.WriteTo.Console(new RenderedCompactJsonFormatter());
      }
    });

    var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

    builder.Services.AddOpenTelemetry()
      .ConfigureResource(r => r.AddService(serviceName))
      .WithTracing(tracing =>
      {
        tracing
          .AddAspNetCoreInstrumentation(o =>
            o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
          .AddHttpClientInstrumentation()
          // The MassTransit outbox/inbox polls and cleans its tables every second; that is noise, not work.
          .AddEntityFrameworkCoreInstrumentation(o =>
            o.Filter = (_, command) =>
              command.CommandText is not { } sql
              || !(sql.Contains("OutboxState") || sql.Contains("OutboxMessage") || sql.Contains("InboxState")))
          // MassTransit puts the trace context in the message headers, so a checkout stays one trace.
          .AddSource("MassTransit");

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
          tracing.AddOtlpExporter();
        }
      });

    return builder;
  }

  /// <summary>One log line per HTTP request, without the health probes.</summary>
  public static WebApplication UseFStoreRequestLogging(this WebApplication app)
  {
    app.UseSerilogRequestLogging(o =>
      o.GetLevel = (ctx, _, ex) =>
        ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
        : ctx.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose
        : LogEventLevel.Information);
    return app;
  }

  private sealed class TraceEnricher : ILogEventEnricher
  {
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory factory)
    {
      var activity = Activity.Current;
      if (activity is null) return;
      logEvent.AddPropertyIfAbsent(factory.CreateProperty("TraceId", activity.TraceId.ToString()));
      logEvent.AddPropertyIfAbsent(factory.CreateProperty("SpanId", activity.SpanId.ToString()));
    }
  }
}
