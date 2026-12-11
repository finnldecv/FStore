using System.Diagnostics;
using FStore.Common.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace FStore.Common.Middleware;

/// <summary>
/// Converts exceptions to RFC 7807 problem details. Known exceptions keep their own safe message;
/// everything else becomes a generic 500. Full detail is only ever written to the server log.
/// </summary>
public class ExceptionMiddleware
{
  internal const string GenericServerError = "An unexpected error occurred.";

  private readonly RequestDelegate _next;
  private readonly ILogger<ExceptionMiddleware> _logger;

  public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
  {
    _next = next;
    _logger = logger;
  }

  public async Task InvokeAsync(HttpContext context)
  {
    try
    {
      await _next(context);
    }
    catch (Exception ex) when (!context.Response.HasStarted)
    {
      await HandleAsync(context, ex);
    }
  }

  private async Task HandleAsync(HttpContext context, Exception ex)
  {
    var traceId = Activity.Current?.Id ?? context.TraceIdentifier;

    var (status, title, detail) = ex switch
    {
      NotFoundException => (StatusCodes.Status404NotFound, "Not Found", ex.Message),
      UnauthorizedException => (StatusCodes.Status401Unauthorized, "Unauthorized", ex.Message),
      ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden", ex.Message),
      ConflictException => (StatusCodes.Status409Conflict, "Conflict", ex.Message),
      ServiceUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Service Unavailable", ex.Message),
      ValidationException => (StatusCodes.Status400BadRequest, "Validation Failed", "One or more validation errors occurred."),
      AppException => (StatusCodes.Status400BadRequest, "Bad Request", ex.Message),
      _ => (StatusCodes.Status500InternalServerError, "Server Error", GenericServerError)
    };

    if (status >= 500)
      _logger.LogError(ex, "Unhandled exception for {Method} {Path} (trace {TraceId})",
        context.Request.Method, context.Request.Path, traceId);
    else
      _logger.LogWarning("{ExceptionType} for {Method} {Path} (trace {TraceId}): {Message}",
        ex.GetType().Name, context.Request.Method, context.Request.Path, traceId, ex.Message);

    var problem = new ProblemDetails
    {
      Status = status,
      Title = title,
      Detail = detail,
      Type = $"https://httpstatuses.io/{status}",
      Instance = context.Request.Path
    };
    problem.Extensions["traceId"] = traceId;
    // Kept so existing clients that read `error` keep working.
    problem.Extensions["error"] = detail;

    if (ex is ValidationException validation)
    {
      problem.Extensions["errors"] = validation.Errors
        .GroupBy(e => e.PropertyName)
        .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
      problem.Extensions["error"] = string.Join("; ", validation.Errors.Select(e => e.ErrorMessage));
    }

    context.Response.Clear();
    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
  }
}
