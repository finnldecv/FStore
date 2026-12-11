using FStore.Identity.Domain.Constants;
using FluentValidation;

namespace FStore.Identity.Application.Features.Users.Queries.GetUsers;

public class GetUsersQueryValidator : AbstractValidator<GetUsersQuery>
{
  public GetUsersQueryValidator()
  {
    RuleFor(q => q.PageNumber).GreaterThanOrEqualTo(1);
    RuleFor(q => q.PageSize).GreaterThanOrEqualTo(1);
    RuleFor(q => q.Search).MaximumLength(200);
    RuleFor(q => q.Role)
      .Must(r => UserRoles.All.Contains(r!))
      .When(q => !string.IsNullOrWhiteSpace(q.Role))
      .WithMessage("Role must be one of: " + string.Join(", ", UserRoles.All) + ".");
  }
}
