using FStore.Payment.Domain.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace FStore.Payment.Infrastructure.Data;

public class PaymentDbContext : DbContext
{
  public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options) { }

  public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<PaymentRecord>().Property(p => p.Amount).HasColumnType("decimal(18,2)");
    // One payment per order: the final guard against a double charge.
    modelBuilder.Entity<PaymentRecord>().HasIndex(p => p.OrderId).IsUnique();
    // Transactional outbox and consumer inbox tables (MassTransit).
    modelBuilder.AddInboxStateEntity();
    modelBuilder.AddOutboxMessageEntity();
    modelBuilder.AddOutboxStateEntity();
    base.OnModelCreating(modelBuilder);
  }
}
