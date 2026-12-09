using AwesomeAssertions;
using FStore.Catalog.Domain.Entities;

namespace FStore.Catalog.UnitTests.Entities;

public class ProductStockTests
{
  private static Product WithStock(int stock) => new() { Name = "P", StockQuantity = stock };

  [Fact]
  public void ReserveStockWithEnoughStockDecrementsAndReturnsTrue()
  {
    var product = WithStock(5);

    product.ReserveStock(2).Should().BeTrue();

    product.StockQuantity.Should().Be(3);
  }

  [Fact]
  public void ReserveStockExactlyAllStockSucceeds()
  {
    var product = WithStock(2);

    product.ReserveStock(2).Should().BeTrue();

    product.StockQuantity.Should().Be(0);
  }

  [Fact]
  public void ReserveStockWithTooLittleStockReturnsFalseAndLeavesStockUnchanged()
  {
    var product = WithStock(1);

    product.ReserveStock(2).Should().BeFalse();

    product.StockQuantity.Should().Be(1);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void ReserveStockWithNonPositiveQuantityThrows(int quantity)
  {
    var act = () => WithStock(5).ReserveStock(quantity);

    act.Should().Throw<ArgumentException>();
  }

  [Fact]
  public void ReleaseStockIncrementsStock()
  {
    var product = WithStock(3);

    product.ReleaseStock(2);

    product.StockQuantity.Should().Be(5);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void ReleaseStockWithNonPositiveQuantityThrows(int quantity)
  {
    var act = () => WithStock(5).ReleaseStock(quantity);

    act.Should().Throw<ArgumentException>();
  }
}
