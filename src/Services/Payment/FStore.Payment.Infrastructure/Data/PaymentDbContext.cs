using FStore.Payment.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FStore.Payment.Infrastructure.Data;

public class PaymentDbContext : DbContext
{
  public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options) { }

  public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<PaymentRecord>().Property(p => p.Amount).HasColumnType("decimal(18,2)");
    base.OnModelCreating(modelBuilder);
  }
}
