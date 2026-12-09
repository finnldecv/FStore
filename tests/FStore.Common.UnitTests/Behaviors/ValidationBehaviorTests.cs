using AwesomeAssertions;
using FluentValidation;
using FStore.Common.Behaviors;
using MediatR;

namespace FStore.Common.UnitTests.Behaviors;

public class ValidationBehaviorTests
{
  private record Ping(string Name) : IRequest<string>;

  private class NameRequired : AbstractValidator<Ping>
  {
    public NameRequired() => RuleFor(x => x.Name).NotEmpty();
  }

  private class NameMinLength : AbstractValidator<Ping>
  {
    public NameMinLength() => RuleFor(x => x.Name).MinimumLength(2);
  }

  private class NameShort : AbstractValidator<Ping>
  {
    public NameShort() => RuleFor(x => x.Name).MaximumLength(3);
  }

  private static Task<string> Run(IEnumerable<IValidator<Ping>> validators, Ping request, Action? onNext = null) =>
    new ValidationBehavior<Ping, string>(validators).Handle(request, () =>
    {
      onNext?.Invoke();
      return Task.FromResult("ok");
    }, CancellationToken.None);

  [Fact]
  public async Task WithNoValidatorsItCallsNext()
  {
    (await Run([], new Ping(""))).Should().Be("ok");
  }

  [Fact]
  public async Task ValidRequestCallsNext()
  {
    (await Run([new NameRequired(), new NameShort()], new Ping("abc"))).Should().Be("ok");
  }

  [Fact]
  public async Task FailureThrowsAndNextIsNotCalled()
  {
    var called = false;
    var act = () => Run([new NameRequired()], new Ping(""), () => called = true);

    var ex = await act.Should().ThrowAsync<ValidationException>();
    ex.Which.Errors.Should().ContainSingle();
    called.Should().BeFalse();
  }

  [Fact]
  public async Task EveryValidatorRunsAndFailuresAreCombined()
  {
    var act = () => Run([new NameRequired(), new NameMinLength()], new Ping(""));

    var ex = await act.Should().ThrowAsync<ValidationException>();
    ex.Which.Errors.Select(e => e.ErrorMessage).Should().Contain(m => m.Contains("at least 2"))
      .And.Contain(m => m.Contains("must not be empty"));
  }
}
