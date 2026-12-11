using FStore.Identity.Domain.Constants;
using FluentValidation;

namespace FStore.Identity.Application.Features.Users.Commands.SetUserRoles;

public class SetUserRolesCommandValidator : AbstractValidator<SetUserRolesCommand>
{
  public SetUserRolesCommandValidator()
  {
    RuleFor(c => c.Roles)
      .NotNull().WithMessage("Roles are required.")
      .NotEmpty().WithMessage("At least one role is required.");

    When(c => c.Roles is { Count: > 0 }, () =>
    {
      RuleFor(c => c.Roles)
        .Must(r => r.Distinct(StringComparer.OrdinalIgnoreCase).Count() == r.Count)
        .WithMessage("Roles must not contain duplicates.");

      RuleForEach(c => c.Roles)
        .Must(r => r is not null && UserRoles.All.Contains(r))
        .WithMessage("Unknown role. Roles must be one of: " + string.Join(", ", UserRoles.All) + ".");
    });
  }
}
