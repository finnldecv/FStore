namespace FStore.Catalog.Domain.Entities;

/// <summary>An extra gallery image of a product. Ordered by <see cref="SortOrder"/>.</summary>
public class ProductImage
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid ProductId { get; set; }
  public string Url { get; set; } = string.Empty;
  public int SortOrder { get; set; }
}
