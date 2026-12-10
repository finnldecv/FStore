using AwesomeAssertions;
using FStore.Catalog.Application.Features.Products.Commands;

namespace FStore.Catalog.UnitTests.Seed;

public class ProductImageOptionsTests
{
  [Fact]
  public void ParsesSpacesAndCommas()
  {
    var o = new ProductImageOptions { AllowedOrigins = "https://a.test, https://b.test  http://c.test:8080" };
    o.Origins.Should().Equal("https://a.test", "https://b.test", "http://c.test:8080");
    o.IsRestricted.Should().BeTrue();
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public void EmptyIsNotRestricted(string? raw)
  {
    new ProductImageOptions { AllowedOrigins = raw! }.IsRestricted.Should().BeFalse();
    ProductImageOptions.Validate(raw).Should().BeNull();
  }

  [Theory]
  [InlineData("https://a.test/images")]
  [InlineData("https://a.test/")]
  [InlineData("ftp://a.test")]
  [InlineData("a.test")]
  [InlineData("https://a.test, ftp://b.test")]
  [InlineData("https://a.test?x=1")]
  public void RejectsEntriesThatAreNotHttpOrigins(string raw) =>
    ProductImageOptions.Validate(raw).Should().NotBeNull();

  [Theory]
  [InlineData("https://a.test")]
  [InlineData("http://localhost:5173 https://b.test:8443")]
  public void AcceptsOrigins(string raw) => ProductImageOptions.Validate(raw).Should().BeNull();
}
