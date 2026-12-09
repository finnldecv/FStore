using FStore.Catalog.Domain.ValueObjects;

namespace FStore.Catalog.Application.Features.Products.DTOs;

public record ProductDto(
  Guid Id,
  string Name,
  string Description,
  decimal Price,
  string Currency,
  int StockQuantity,
  Guid CategoryId,
  string? ImageUrl = null
);