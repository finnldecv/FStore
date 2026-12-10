using FluentValidation;

namespace FStore.Catalog.Application.Features.Products.Queries.GetProducts;

public class GetProductsQueryValidator : AbstractValidator<GetProductsQuery>
{
  public GetProductsQueryValidator()
  {
    RuleFor(x => x.SortBy).IsInEnum().WithMessage("Unknown sort order.");
  }
}
