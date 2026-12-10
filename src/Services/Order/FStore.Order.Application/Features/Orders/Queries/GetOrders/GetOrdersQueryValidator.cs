using FluentValidation;

namespace FStore.Order.Application.Features.Orders.Queries.GetOrders;

public class GetOrdersQueryValidator : AbstractValidator<GetOrdersQuery>
{
  public GetOrdersQueryValidator()
  {
    RuleFor(q => q.Status).IsInEnum().When(q => q.Status.HasValue);
    RuleFor(q => q.PageNumber).GreaterThanOrEqualTo(1);
    RuleFor(q => q.PageSize).GreaterThanOrEqualTo(1);
  }
}
