using FStore.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FStore.Catalog.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
  public void Configure(EntityTypeBuilder<Product> builder)
  {
    builder.HasKey(p => p.Id);

    builder.Property(p => p.Name)
    .IsRequired()
    .HasMaxLength(200);

    builder.Property(p => p.Description)
    .HasMaxLength(2000);

    builder.Property(p => p.ImageUrl)
    .HasMaxLength(2048);

    builder.Property(p => p.SalePrice)
    .HasColumnType("decimal(18,2)");

    builder.HasIndex(p => p.OwnerId);

    builder.Ignore(p => p.EffectivePrice);

    builder.Navigation(p => p.AdditionalImages)
    .UsePropertyAccessMode(PropertyAccessMode.Property);

    builder.Property(p => p.RowVersion)
    .IsRowVersion();

    builder.OwnsOne(p => p.Price, money =>
    {
      money.Property(m => m.Amount)
      .HasColumnName("Price")
      .HasColumnType("decimal(18,2)")
      .IsRequired();
      
      money.Property(m => m.Currency)
      .HasColumnName("Currency")
      .HasMaxLength(3)
      .IsRequired();
    });
  }
}