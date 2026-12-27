using System.Globalization;
using FluentAssertions;
using ProductDetails.Api.GraphQL.Products;
using ProductDetails.Api.GraphQL.ProductTags;
using ProductDetails.Domain.Tags;

namespace ProductDetails.Api.Tests.GraphQL;

public class TagTextTests
{
    [Fact]
    public void SaveTag_UsesCurrentPrices()
    {
        var product = new ProductModel("stockcode", "name", "description", "image", Price: 80m, WasPrice: 120m);
        var storedTag = new TagModel(nameof(TagKind.Promotion), nameof(TagCategory.Save), "Save", 19m);

        var tags = TagText.WithCurrentSaving(product, [storedTag]);

        var tag = tags.Should().ContainSingle().Subject;
        tag.Value.Should().Be(40m);
        tag.Text.Should().Contain("40");
    }

    [Fact]
    public void SaveTag_IgnoresTheCultureOfTheServer()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
        try
        {
            TagText.For(TagCategory.Save, 1234.5m).Should().Be("Save $1,234.50");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void NonSaveTagsAndProductsWithoutWasPrice_AreUnchanged()
    {
        var product = new ProductModel("stockcode", "name", "description", "image", Price: 80m, WasPrice: 120m);
        var flashDeal = new TagModel(nameof(TagKind.Promotion), nameof(TagCategory.FlashDeal), "Flash Deal", null);
        var save = new TagModel(nameof(TagKind.Promotion), nameof(TagCategory.Save), "Save", 19m);

        TagText.WithCurrentSaving(product, [flashDeal]).Should().Equal(flashDeal);
        TagText.WithCurrentSaving(product with { WasPrice = null }, [save]).Should().Equal(save);
    }
}
