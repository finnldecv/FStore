using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.Infrastructure.Data;
using FStore.Common.Auth;
using MediatR;

namespace FStore.Catalog.Application.Features.Products.Commands.CreateProduct;

public class CreateProductCommandHandler : IRequestHandler<CreateProductCommand, ProductDto>
{
  private readonly CatalogDbContext _context;
  private readonly ICurrentUser _currentUser;

  public CreateProductCommandHandler(CatalogDbContext context, ICurrentUser currentUser)
  {
    _context = context;
    _currentUser = currentUser;
  }

  public async Task<ProductDto> Handle(CreateProductCommand request, CancellationToken ct)
  {
    var product = new Product
    {
      Name = request.Name,
      Description = request.Description,
      Price = Money.Usd(request.Price),
      StockQuantity = request.StockQuantity,
      CategoryId = request.CategoryId,
      ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim()
    };

    product.SetSalePrice(request.SalePrice);
    product.SetAdditionalImages(ProductImageInput.Clean(request.AdditionalImageUrls));
    // The owner comes only from the token; the command has no owner field, so a client cannot choose it.
    product.AssignOwner(_currentUser.UserId);

    _context.Products.Add(product);
    await _context.SaveChangesAsync(ct);
    return product.ToDto(includeOwner: true);
  }
}
