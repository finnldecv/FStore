using FStore.Identity.Domain.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FStore.Identity.Infrastructure.Data;

public class IdentityDbContext : IdentityDbContext<ApplicationUser, IdentityRole, string>, IDataProtectionKeyContext
{
  public IdentityDbContext(DbContextOptions<IdentityDbContext> options) : base(options) { }

  public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
  public DbSet<RefreshToken> RefreshTokens { get; set; } = null!;

  protected override void OnModelCreating(ModelBuilder builder)
  {
    base.OnModelCreating(builder);

    builder.Entity<ApplicationUser>(entity =>
    {
      entity.Property(u => u.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
      entity.HasIndex(u => new { u.CreatedAt, u.Id });
    });

    builder.Entity<RefreshToken>(entity =>
    {
      entity.HasKey(t => t.Id);
      entity.Property(t => t.UserId).IsRequired().HasMaxLength(450);
      entity.Property(t => t.TokenHash).IsRequired().HasMaxLength(64);
      entity.Property(t => t.CreatedByIp).HasMaxLength(45);
      entity.HasIndex(t => t.TokenHash).IsUnique();
      entity.HasIndex(t => new { t.UserId, t.FamilyId });
      entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    });
  }
}