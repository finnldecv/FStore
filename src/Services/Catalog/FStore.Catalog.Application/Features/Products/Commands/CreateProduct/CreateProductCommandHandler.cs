using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.Infrastructure.Data;
using MediatR;

namespace FStore.Catalog.Application.Features.Products.Commands.CreateProduct;

public class CreateProductCommandHandler : IRequestHandler<CreateProductCommand, ProductDto>
{
  private readonly CatalogDbContext _context;
  public CreateProductCommandHandler(CatalogDbContext context) => _context = context;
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

    _context.Products.Add(product);
    await _context.SaveChangesAsync(ct);
    return product.ToDto();
  }
}