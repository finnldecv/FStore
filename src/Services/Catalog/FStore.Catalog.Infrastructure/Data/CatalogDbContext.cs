using FStore.Catalog.Domain.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace FStore.Catalog.Infrastructure.Data;

public class CatalogDbContext : DbContext
{
  public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options) { }
  
  public DbSet<Product> Products => Set<Product>();
  public DbSet<Category> Categories => Set<Category>();
  public DbSet<StockReservation> StockReservations => Set<StockReservation>();
  public DbSet<ProductImage> ProductImages => Set<ProductImage>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);
    // Transactional outbox and consumer inbox tables (MassTransit).
    modelBuilder.AddInboxStateEntity();
    modelBuilder.AddOutboxMessageEntity();
    modelBuilder.AddOutboxStateEntity();
    base.OnModelCreating(modelBuilder);
  }
}