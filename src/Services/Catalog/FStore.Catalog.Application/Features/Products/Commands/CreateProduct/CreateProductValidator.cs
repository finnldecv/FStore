using FluentValidation;
using Microsoft.Extensions.Options;

namespace FStore.Catalog.Application.Features.Products.Commands.CreateProduct;

public class CreateProductValidator : AbstractValidator<CreateProductCommand>
{
  public CreateProductValidator(IOptions<ProductImageOptions> imageOptions)
  {
    RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    RuleFor(x => x.Price).GreaterThan(0);
    RuleFor(x => x.StockQuantity).GreaterThanOrEqualTo(0);
    RuleFor(x => x.ImageUrl).MustBeValidImageUrl(imageOptions.Value);
  }
}