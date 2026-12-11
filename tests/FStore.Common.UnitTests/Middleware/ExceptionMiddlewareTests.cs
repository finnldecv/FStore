using System.Text.Json;
using FStore.Common.Exceptions;
using FStore.Common.Middleware;
using FluentValidation;
using FluentValidation.Results;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Common.UnitTests.Middleware;

public class ExceptionMiddlewareTests
{
  private static async Task<(int Status, string ContentType, JsonElement Body)> Run(Exception ex, ILogger<ExceptionMiddleware>? logger = null)
  {
    var middleware = new ExceptionMiddleware(_ => throw ex, logger ?? NullLogger<ExceptionMiddleware>.Instance);
    var context = new DefaultHttpContext();
    context.Response.Body = new MemoryStream();

    await middleware.InvokeAsync(context);

    context.Response.Body.Position = 0;
    var body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body);
    return (context.Response.StatusCode, context.Response.ContentType ?? "", body);
  }

  [Theory]
  [MemberData(nameof(KnownExceptions))]
  public async Task KnownExceptionsMapToTheirStatus(Exception ex, int expected)
  {
    var (status, contentType, body) = await Run(ex);

    status.Should().Be(expected);
    contentType.Should().StartWith("application/problem+json");
    body.GetProperty("status").GetInt32().Should().Be(expected);
    body.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
    body.GetProperty("error").GetString().Should().Be(body.GetProperty("detail").GetString());
  }

  public static IEnumerable<object[]> KnownExceptions() =>
  [
    [new NotFoundException("Order", 1), 404],
    [new UnauthorizedException("nope"), 401],
    [new ConflictException("dup"), 409],
    [new ForbiddenException("no"), 403],
    [new AppException("bad"), 400]
  ];

  [Fact]
  public async Task ValidationErrorsAreGroupedPerField()
  {
    var ex = new ValidationException([new ValidationFailure("Email", "Email is required"), new ValidationFailure("Email", "Email is invalid")]);

    var (status, _, body) = await Run(ex);

    status.Should().Be(400);
    body.GetProperty("errors").GetProperty("Email").GetArrayLength().Should().Be(2);
  }

  [Fact]
  public async Task UnknownExceptionReturnsGenericBodyWithoutLeakingDetail()
  {
    var ex = new InvalidOperationException("secret connection string", new Exception("inner secret"));

    var (status, _, body) = await Run(ex);

    status.Should().Be(500);
    var raw = body.GetRawText();
    raw.Should().NotContain("secret").And.NotContain("InvalidOperationException");
    body.GetProperty("detail").GetString().Should().Be("An unexpected error occurred.");
  }

  [Fact]
  public async Task UnknownExceptionIsLoggedInFullOnTheServer()
  {
    var logger = Substitute.For<ILogger<ExceptionMiddleware>>();
    logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
    var ex = new InvalidOperationException("boom");

    await Run(ex, logger);

    logger.Received().Log(
      LogLevel.Error,
      Arg.Any<EventId>(),
      Arg.Any<object>(),
      ex,
      Arg.Any<Func<object, Exception?, string>>());
  }
}
