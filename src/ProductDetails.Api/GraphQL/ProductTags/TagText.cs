using System.Globalization;
using ProductDetails.Api.GraphQL.Products;
using ProductDetails.Domain.Tags;

namespace ProductDetails.Api.GraphQL.ProductTags;

public static class TagText
{
    public static string For(TagCategory category, decimal? value) => category switch
    {
        TagCategory.New => "New",
        TagCategory.Save => string.Create(CultureInfo.InvariantCulture, $"Save ${value:N2}"),
        TagCategory.BestSeller => "Best Seller",
        TagCategory.FlashDeal => "Flash Deal",
        TagCategory.Clearance => "Clearance",
        _ => ""
    };

    public static TagModel[] WithCurrentSaving(ProductModel product, TagModel[] tags)
    {
        if (product.WasPrice is not { } wasPrice)
        {
            return tags;
        }

        var saving = wasPrice - product.Price;
        return tags.Select(tag => tag.Category == nameof(TagCategory.Save)
            ? tag with { Value = saving, Text = For(TagCategory.Save, saving) }
            : tag).ToArray();
    }
}
