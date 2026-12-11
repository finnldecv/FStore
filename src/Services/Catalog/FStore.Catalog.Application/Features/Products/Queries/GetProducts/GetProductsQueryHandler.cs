using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.Infrastructure.Data;
using FStore.Common.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FStore.Catalog.Application.Features.Products.Queries.GetProducts;

public class GetProductsQueryHandler : IRequestHandler<GetProductsQuery, PagedResult<ProductDto>>
{
  private readonly CatalogDbContext _context;
  public GetProductsQueryHandler(CatalogDbContext context) => _context = context;
  public async Task<PagedResult<ProductDto>> Handle(GetProductsQuery request, CancellationToken ct)
  {
    var query = _context.Products.AsNoTracking();

    if (!string.IsNullOrWhiteSpace(request.SearchTerm))
    {
      var term = request.SearchTerm.ToLower();
      query = query.Where(p =>
        p.Name.ToLower().Contains(term) ||
        p.Description.ToLower().Contains(term)
      );
    }

    if (request.CategoryId.HasValue && request.CategoryId.Value != Guid.Empty)
    {
      query = query.Where(p => p.CategoryId == request.CategoryId.Value);
    }

    if (request.MinPrice.HasValue)
    {
      query = query.Where(p => p.Price.Amount >= request.MinPrice.Value);
    }

    if (request.MaxPrice.HasValue)
    {
      query = query.Where(p => p.Price.Amount <= request.MaxPrice.Value);
    }

    var totalCount = await query.CountAsync(ct);

    // Sort by what the shopper pays (sale price when set); Id keeps paging stable across equal keys.
    var ordered = request.SortBy switch
    {
      ProductSortBy.Name => query.OrderBy(p => p.Name).ThenBy(p => p.Id),
      ProductSortBy.PriceAsc => query.OrderBy(p => p.SalePrice ?? p.Price.Amount).ThenBy(p => p.Id),
      ProductSortBy.PriceDesc => query.OrderByDescending(p => p.SalePrice ?? p.Price.Amount).ThenBy(p => p.Id),
      _ => query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
    };

    var products = await ordered
      .Skip((request.PageNumber - 1) * request.PageSize)
      .Take(request.PageSize)
      .Include(p => p.AdditionalImages)
      .ToListAsync(ct);
    var items = products.Select(p => p.ToDto(request.IncludeOwner)).ToList();

    return new PagedResult<ProductDto>
    {
      Items = items,
      TotalCount = totalCount,
      PageNumber = request.PageNumber,
      PageSize = request.PageSize
    };
  }
}