using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Common.Models;
using MediatR;

namespace FStore.Catalog.Application.Features.Products.Queries.GetMyProducts;

/// <summary>The caller's own products, newest first. The caller comes from the token.</summary>
public record GetMyProductsQuery(int PageNumber = 1, int PageSize = 12) : IRequest<PagedResult<ProductDto>>;
