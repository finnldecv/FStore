using FStore.Order.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FStore.Order.Infrastructure.Data.Configurations;

public class EmailLogConfiguration : IEntityTypeConfiguration<EmailLog>
{
  public void Configure(EntityTypeBuilder<EmailLog> builder)
  {
    builder.ToTable("EmailLogs");
    builder.HasKey(l => l.Id);
    builder.Property(l => l.Kind).IsRequired().HasMaxLength(32);
    builder.HasIndex(l => new { l.OrderId, l.Kind }).IsUnique();
  }
}
