using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.Infrastructure.Data;
using FStore.Common.Auth;
using FStore.Common.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FStore.Catalog.Application.Features.Products.Queries.GetMyProducts;

public class GetMyProductsQueryHandler : IRequestHandler<GetMyProductsQuery, PagedResult<ProductDto>>
{
  public const int MaxPageSize = 50;

  private readonly CatalogDbContext _context;
  private readonly ICurrentUser _currentUser;

  public GetMyProductsQueryHandler(CatalogDbContext context, ICurrentUser currentUser)
  {
    _context = context;
    _currentUser = currentUser;
  }

  public async Task<PagedResult<ProductDto>> Handle(GetMyProductsQuery request, CancellationToken ct)
  {
    var me = _currentUser.UserId;
    var pageNumber = Math.Max(1, request.PageNumber);
    var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

    var query = _context.Products.AsNoTracking().Where(p => p.OwnerId == me);
    var totalCount = await query.CountAsync(ct);

    var products = await query
      .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
      .Skip((pageNumber - 1) * pageSize)
      .Take(pageSize)
      .Include(p => p.AdditionalImages)
      .ToListAsync(ct);

    return new PagedResult<ProductDto>
    {
      Items = products.Select(p => p.ToDto(includeOwner: true)).ToList(),
      TotalCount = totalCount,
      PageNumber = pageNumber,
      PageSize = pageSize
    };
  }
}
