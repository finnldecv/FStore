namespace FStore.Catalog.Application.Features.Products.Commands;

public static class ProductImageInput
{
  /// <summary>Trims the URLs and drops blank entries, keeping the order.</summary>
  public static List<string> Clean(IEnumerable<string>? urls) =>
    (urls ?? Enumerable.Empty<string>())
      .Where(u => !string.IsNullOrWhiteSpace(u))
      .Select(u => u.Trim())
      .ToList();
}
