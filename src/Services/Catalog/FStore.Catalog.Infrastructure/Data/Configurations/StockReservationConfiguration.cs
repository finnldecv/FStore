using FStore.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FStore.Catalog.Infrastructure.Data.Configurations;

public class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
  public void Configure(EntityTypeBuilder<StockReservation> builder)
  {
    builder.ToTable("StockReservations");
    builder.HasKey(r => r.Id);

    builder.Property(r => r.Status).HasConversion<int>().IsRequired();

    builder.HasIndex(r => new { r.OrderId, r.ProductId }).IsUnique();
    builder.HasIndex(r => r.OrderId);
  }
}
