using FluentValidation;
using FStore.Catalog.Domain.Entities;
using Microsoft.Extensions.Options;

namespace FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;

public class UpdateProductValidator : AbstractValidator<UpdateProductCommand>
{
  public UpdateProductValidator(IOptions<ProductImageOptions> imageOptions)
  {
    RuleFor(x => x.Id).NotEmpty();
    RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    RuleFor(x => x.Price).GreaterThan(0);
    RuleFor(x => x.StockQuantity).GreaterThanOrEqualTo(0);
    RuleFor(x => x.ImageUrl).MustBeValidImageUrl(imageOptions.Value);
    RuleFor(x => x.SalePrice)
      .GreaterThan(0).When(x => x.SalePrice.HasValue)
      .LessThan(x => x.Price).When(x => x.SalePrice.HasValue)
      .WithMessage("Sale price must be below the regular price.");
    RuleFor(x => x.AdditionalImageUrls)
      .Must(l => l is null || l.Count <= Product.MaxAdditionalImages)
      .WithMessage($"A product can have at most {Product.MaxAdditionalImages} additional images.");
    RuleForEach(x => x.AdditionalImageUrls).MustBeValidImageUrl(imageOptions.Value);
  }
}