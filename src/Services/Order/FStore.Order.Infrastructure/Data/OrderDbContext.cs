using FStore.Order.Domain.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace FStore.Order.Infrastructure.Data;

public class OrderDbContext : DbContext
{
  public OrderDbContext(DbContextOptions<OrderDbContext> options) : base(options) {}

  public DbSet<OrderEntity> Orders => Set<OrderEntity>();
  public DbSet<OrderItem> OrderItems => Set<OrderItem>();
  public DbSet<EmailLog> EmailLogs => Set<EmailLog>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderDbContext).Assembly);
    // Transactional outbox and consumer inbox tables (MassTransit).
    modelBuilder.AddInboxStateEntity();
    modelBuilder.AddOutboxMessageEntity();
    modelBuilder.AddOutboxStateEntity();
    base.OnModelCreating(modelBuilder);
  }
}