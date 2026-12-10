using AwesomeAssertions;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;

namespace FStore.Catalog.UnitTests.Entities;

public class ProductSaleAndImagesTests
{
  private static Product NewProduct(decimal price = 100m) => new() { Name = "P", Price = Money.Usd(price) };

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(100)]
  [InlineData(150)]
  public void SetSalePriceRejectsValuesThatAreNotPositiveAndBelowPrice(double sale)
  {
    var product = NewProduct();

    var act = () => product.SetSalePrice((decimal)sale);

    act.Should().Throw<ArgumentException>();
    product.SalePrice.Should().BeNull();
  }

  [Fact]
  public void SetSalePriceAcceptsTwoDecimalsAndRejectsThree()
  {
    var product = NewProduct(1m);

    product.SetSalePrice(0.80m);
    product.SalePrice.Should().Be(0.80m);

    var act = () => product.SetSalePrice(0.801m);
    act.Should().Throw<ArgumentException>();
    product.SalePrice.Should().Be(0.80m);
  }

  [Fact]
  public void SetSalePriceStoresValueAndEffectivePriceUsesIt()
  {
    var product = NewProduct();

    product.SetSalePrice(80m);

    product.SalePrice.Should().Be(80m);
    product.EffectivePrice.Should().Be(80m);
  }

  [Fact]
  public void SetSalePriceRejectsMoreThanTwoDecimalPlaces()
  {
    var product = NewProduct(1m);

    var act = () => product.SetSalePrice(0.801m);

    act.Should().Throw<ArgumentException>();
    product.SalePrice.Should().BeNull();
  }

  [Fact]
  public void SetSalePriceAcceptsTwoDecimalPlacesBelowTheRegularPrice()
  {
    var product = NewProduct(1m);

    product.SetSalePrice(0.80m);

    product.SalePrice.Should().Be(0.80m);
  }

  [Fact]
  public void SetSalePriceNullClearsTheSale()
  {
    var product = NewProduct();
    product.SetSalePrice(80m);

    product.SetSalePrice(null);

    product.SalePrice.Should().BeNull();
    product.EffectivePrice.Should().Be(100m);
  }

  [Theory]
  [InlineData(80, true)]
  [InlineData(70, true)]
  [InlineData(90, false)]
  public void ChangePriceClearsSaleWhenNewPriceIsAtOrBelowIt(double newPrice, bool cleared)
  {
    var product = NewProduct();
    product.SetSalePrice(80m);

    product.ChangePrice((decimal)newPrice);

    (product.SalePrice is null).Should().Be(cleared);
    product.Price.Amount.Should().Be((decimal)newPrice);
  }

  [Fact]
  public void SetAdditionalImagesKeepsOrderAndReplacesPreviousOnes()
  {
    var product = NewProduct();
    product.SetAdditionalImages(new[] { "https://a/1.png", "https://a/2.png" });

    product.SetAdditionalImages(new[] { "https://a/3.png" });

    product.AdditionalImages.Should().ContainSingle()
      .Which.Should().Match<ProductImage>(i => i.Url == "https://a/3.png" && i.SortOrder == 0);
  }

  [Fact]
  public void SetAdditionalImagesRejectsAFifthImage()
  {
    var product = NewProduct();
    var urls = Enumerable.Range(1, 5).Select(i => $"https://a/{i}.png");

    var act = () => product.SetAdditionalImages(urls);

    act.Should().Throw<ArgumentException>();
  }
}
