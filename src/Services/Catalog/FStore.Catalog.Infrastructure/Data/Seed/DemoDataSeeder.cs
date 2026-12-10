using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Catalog.Infrastructure.Data.Seed;

/// <summary>
/// Fills an empty catalogue with demo categories and products. It writes through the DbContext (no MediatR, no events)
/// in a single SaveChanges, and does nothing when the catalogue already has data.
/// </summary>
public static class DemoDataSeeder
{
  private sealed record Item(string Name, string Slug, decimal Price, int Stock, string Description, bool HasImage = true);

  private static readonly (string Category, Item[] Products)[] Data =
  [
    ("Footwear",
    [
      new("Trail Runner", "trail-runner", 89.00m, 25, "Grippy lugged outsole and a cushioned midsole for long days on dirt."),
      new("Court Classic", "court-classic", 74.50m, 40, "A clean low-top for the court and the street."),
      new("Everyday Slip-On", "everyday-slip-on", 59.00m, 18, "Easy to put on, comfortable from the first step."),
      new("Winter Boot", "winter-boot", 129.00m, 8, "Waterproof, insulated and ready for snow."),
      new("Studio Sandal", "studio-sandal", 39.00m, 0, "Light sandal with a contoured footbed. Currently sold out."),
    ]),
    ("Apparel",
    [
      new("Merino Base Layer", "merino-base-layer", 64.00m, 30, "Soft merino that stays warm and does not hold odour."),
      new("Rain Shell Jacket", "rain-shell-jacket", 149.00m, 12, "Packable, taped seams, and a hood that stays put."),
      new("Training Tee", "training-tee", 29.00m, 50, "Breathable, quick-drying everyday training shirt."),
      new("Fleece Hoodie", "fleece-hoodie", 79.00m, 22, "Heavyweight fleece with a roomy kangaroo pocket."),
      new("Tapered Joggers", "tapered-joggers", 54.00m, 35, "Stretch fabric with a tapered leg and zip pockets."),
    ]),
    ("Accessories",
    [
      new("Canvas Backpack", "canvas-backpack", 69.00m, 20, "Roll-top canvas pack with a padded laptop sleeve."),
      new("Wool Beanie", "wool-beanie", 24.00m, 45, "Warm ribbed knit that fits close."),
      new("Sport Cap", "sport-cap", 22.00m, 60, "Lightweight cap with a moisture-wicking band."),
      new("Crew Socks 3-Pack", "crew-socks-3-pack", 18.00m, 100, "Cushioned cotton-blend socks, three pairs."),
      new("Leather Belt", "leather-belt", 35.00m, 3, "Full-grain leather with a brushed metal buckle. Almost gone."),
    ]),
    ("Equipment",
    [
      new("Yoga Mat", "yoga-mat", 42.00m, 28, "Non-slip 6 mm mat with an alignment grid."),
      new("Resistance Bands Set", "resistance-bands-set", 26.00m, 40, "Five bands from light to heavy, with a carry bag."),
      new("Insulated Bottle", "insulated-bottle", 31.00m, 55, "Keeps drinks cold for a day or hot for twelve hours."),
      new("Foam Roller", "foam-roller", 33.00m, 15, "Firm roller for warm-ups and recovery.", HasImage: false),
      new("Pro Squat Rack", "pro-squat-rack", 10500.00m, 2, "Commercial-grade rack. Priced above the mock payment limit."),
    ]),
  ];

  /// <summary>Product and category counts the seed creates.</summary>
  public static int CategoryCount => Data.Length;
  public static int ProductCount => Data.Sum(d => d.Products.Length);

  /// <summary>
  /// Throws when the seed is enabled in Production: a demo flag in a real environment must be noticed, not ignored.
  /// </summary>
  public static void EnsureAllowed(DemoSeedOptions options, bool isProduction)
  {
    if (options.Enabled && isProduction)
    {
      throw new InvalidOperationException(
        "Seed:DemoData:Enabled is true in the Production environment. The demo seed must not run in Production; " +
        "remove SEED_DEMO_DATA from the environment.");
    }
  }

  /// <summary>Returns true when the seed ran, false when it was disabled or the catalogue already had data.</summary>
  public static async Task<bool> SeedAsync(
    CatalogDbContext db, DemoSeedOptions options, ILogger logger, CancellationToken ct = default)
  {
    if (!options.Enabled)
    {
      return false;
    }

    if (await db.Categories.AnyAsync(ct) || await db.Products.AnyAsync(ct))
    {
      logger.LogInformation("Demo seed skipped: catalog already has data");
      return false;
    }

    var baseUrl = options.ImageBaseUrl.TrimEnd('/');
    foreach (var (categoryName, products) in Data)
    {
      var category = new Category(categoryName);
      db.Categories.Add(category);
      foreach (var p in products)
      {
        db.Products.Add(new Product
        {
          Name = p.Name,
          Description = p.Description,
          Price = Money.Usd(p.Price),
          StockQuantity = p.Stock,
          CategoryId = category.Id,
          ImageUrl = p.HasImage ? $"{baseUrl}/{p.Slug}.svg" : null,
        });
      }
    }

    await db.SaveChangesAsync(ct);
    logger.LogInformation("Demo seed added {Categories} categories and {Products} products", CategoryCount, ProductCount);
    return true;
  }
}
