using FStore.Order.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FStore.Order.Infrastructure.Data.Configurations;

public class OrderConfiguration : IEntityTypeConfiguration<OrderEntity>
{
  public void Configure(EntityTypeBuilder<OrderEntity> builder)
  {
    builder.ToTable("Orders");
    builder.HasKey(o => o.Id);

    builder.Property(o => o.UserId).IsRequired();
    builder.HasIndex(o => o.CheckoutId).IsUnique().HasFilter("[CheckoutId] IS NOT NULL");
    // Concurrency token: two admins shipping the same order at once (or a ship racing a cancel) cannot both win.
    builder.Property(o => o.Status).HasConversion<int>().IsRequired().IsConcurrencyToken();
    builder.Property(o => o.ShippingAddress).IsRequired().HasMaxLength(500);
    builder.Property(o => o.Notes).HasMaxLength(2000);
    builder.Property(o => o.CancellationReason).HasMaxLength(500);

    builder.HasMany(o => o.Items)
      .WithOne(i => i.Order!)
      .HasForeignKey(i => i.OrderId)
      .OnDelete(DeleteBehavior.Cascade);

    builder.Ignore(o => o.TotalAmount);
    builder.Property(o => o.UpdatedAt);
  }
}