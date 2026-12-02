using FluentAssertions;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;

namespace ProductDetails.Domain.Tests.Products;

public class ProductTests
{
    [Fact]
    public void Revise_WhenNotOnPromotion_SetsPriceAndDetails()
    {
        var product = new Product("stockcode", "name", "description", "image", price: 100m);

        var revised = product.Revise("new name", "new description", "new image", regularPrice: 120m);

        revised.Price.Should().Be(120m);
        revised.WasPrice.Should().BeNull();
        revised.Name.Should().Be("new name");
        revised.Description.Should().Be("new description");
        revised.Image.Should().Be("new image");
        revised.Stockcode.Should().Be("stockcode");
    }

    [Fact]
    public void Revise_WhenOnPromotion_KeepsSalePriceAndSetsWasPrice()
    {
        var product = new Product("stockcode", "name", "description", "image", price: 80m, wasPrice: 100m);

        var revised = product.Revise("new name", "new description", "new image", regularPrice: 120m);

        revised.Price.Should().Be(80m);
        revised.WasPrice.Should().Be(120m);
    }

    [Theory]
    [InlineData(80)]
    [InlineData(70)]
    public void Revise_WhenOnPromotion_RegularPriceNotAboveSalePrice_Throws(decimal regularPrice)
    {
        var product = new Product("stockcode", "name", "description", "image", price: 80m, wasPrice: 100m);

        var result = () => product.Revise("new name", "new description", "new image", regularPrice);

        result.Should().Throw<InvalidRegularPriceException>();
    }

    [Fact]
    public void Revise_DoesNotMutateOriginal()
    {
        var product = new Product("stockcode", "name", "description", "image", price: 80m, wasPrice: 100m);

        var revised = product.Revise("new name", "new description", "new image", regularPrice: 120m);

        product.Price.Should().Be(80m);
        product.WasPrice.Should().Be(100m);
        product.Name.Should().Be("name");
        revised.Should().NotBeSameAs(product);
    }

    [Theory]
    [InlineData(100.0, 80.0)]
    [InlineData(200.0, 100.0)]
    public void SetPromotionalPrice_ValidPromotionalPrice_ShouldSetPriceAndWasPrice(decimal price, decimal promotionalPrice)
    {
        var product = new Product("stockcode", "name", "description", "image", price);

        product.SetPromotionalPrice(promotionalPrice, "promotionId");

        product.Price.Should().Be(promotionalPrice);
        product.WasPrice.Should().Be(price);
    }

    [Theory]
    [InlineData(100.0, 100.0)]
    [InlineData(100.0, 100.1)]
    [InlineData(100.0, 200.0)]
    public void SetPromotionalPrice_InvalidPromotionalPrice_ShouldThrowInvalidPromotionException(decimal price, decimal promotionalPrice)
    {
        var product = new Product("stockcode", "name", "description", "image", price);

        var result = () => product.SetPromotionalPrice(promotionalPrice, "promotionId");

        result.Should().Throw<InvalidPromotionException>();
    }

    [Fact]
    public void SetPromotionalPrice_WhenAlreadyOnSale_ThrowsAndKeepsRegularPrice()
    {
        var product = new Product("stockcode", "name", "description", "image", price: 80m, wasPrice: 100m);

        var result = () => product.SetPromotionalPrice(70m, "promotionId");

        result.Should().Throw<ProductAlreadyOnSaleException>();
        product.Price.Should().Be(80m);
        product.WasPrice.Should().Be(100m);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void DisablePromotionalPrice_WhenWasPriceIsNullOrZeroOrLessThanZero_ShouldThrowInvalidWasPriceException(int? wasPrice)
    {
        var product = new Product("stockcode", "name", "description", "image", price: 100m, wasPrice);

        var result = () => product.DisablePromotionalPrice("promotionId");

        result.Should().Throw<InvalidWasPriceException>();
    }

    [Fact]
    public void DisablePromotionalPrice_LegacySaleWithoutPromotionId_Reverts()
    {
        var product = new Product("stockcode", "name", "description", "image", price: 80m, wasPrice: 100m);

        product.DisablePromotionalPrice("promotionId").Should().BeTrue();

        product.Price.Should().Be(100m);
        product.WasPrice.Should().BeNull();
    }

    [Fact]
    public void SetPromotionalPrice_RecordsThePromotion_AndOnlyThatPromotionReverts()
    {
        var product = new Product("stockcode", "name", "description", "image", price: 100m);

        product.SetPromotionalPrice(80m, "promo-A");
        product.PromotionId.Should().Be("promo-A");

        product.DisablePromotionalPrice("promo-B").Should().BeFalse();
        product.Price.Should().Be(80m);
        product.WasPrice.Should().Be(100m);
        product.PromotionId.Should().Be("promo-A");

        product.DisablePromotionalPrice("promo-A").Should().BeTrue();
        product.Price.Should().Be(100m);
        product.WasPrice.Should().BeNull();
        product.PromotionId.Should().BeNull();
    }

    [Fact]
    public void Revise_WhenOnPromotion_KeepsThePromotionId()
    {
        var product = new Product("stockcode", "name", "description", "image", price: 80m, wasPrice: 100m, promotionId: "promo-A");

        var revised = product.Revise("new name", "new description", "new image", regularPrice: 120m);

        revised.PromotionId.Should().Be("promo-A");
    }
}
