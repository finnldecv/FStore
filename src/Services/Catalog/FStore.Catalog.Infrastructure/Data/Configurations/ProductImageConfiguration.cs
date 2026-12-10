using FStore.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FStore.Catalog.Infrastructure.Data.Configurations;

public class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
  public void Configure(EntityTypeBuilder<ProductImage> builder)
  {
    builder.HasKey(i => i.Id);
    // Ids are assigned in code; without this EF treats a new image found through the collection as an existing row.
    builder.Property(i => i.Id).ValueGeneratedNever();

    builder.Property(i => i.Url)
      .IsRequired()
      .HasMaxLength(2048);

    builder.HasIndex(i => new { i.ProductId, i.SortOrder });

    builder.HasOne<Product>()
      .WithMany(p => p.AdditionalImages)
      .HasForeignKey(i => i.ProductId)
      .OnDelete(DeleteBehavior.Cascade);
  }
}
