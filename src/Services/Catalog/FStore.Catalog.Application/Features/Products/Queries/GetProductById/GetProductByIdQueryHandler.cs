using System.Data.Common;
using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FStore.Catalog.Application.Features.Categories.Queries.GetCategoryById;

public class GetProductByIdQueryHandler : IRequestHandler<GetProductByIdQuery, ProductDto?>
{
  private readonly CatalogDbContext _context;

  public GetProductByIdQueryHandler(CatalogDbContext context)
  {
    _context = context;
  }
  public async Task<ProductDto?> Handle(GetProductByIdQuery request, CancellationToken ct)
  {
    var product = await _context.Products
      .AsNoTracking()
      .Include(p => p.AdditionalImages)
      .FirstOrDefaultAsync(p => p.Id == request.Id, ct);
    return product?.ToDto(request.IncludeOwner);
  }
}