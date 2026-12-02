using ProductDetails.Domain.Exceptions;

namespace ProductDetails.Domain.Tags;

public record ProductTag
{
    public static readonly IReadOnlySet<TagCategory> ManualCategories =
        new HashSet<TagCategory> { TagCategory.New, TagCategory.BestSeller, TagCategory.Clearance };

    public ProductTag(string stockcode, Tag[] tags)
    {
        Stockcode = stockcode;
        Tags = tags;
    }

    public string Stockcode { get; init; }
    public Tag[] Tags { get; private set; }

    internal void AssignManualTag(TagCategory category)
    {
        EnsureManualCategory(category);

        if (Tags.Any(tag => tag.Category == category && tag.IsEnabled))
        {
            return;
        }

        Tags = [.. Tags, new Tag(TagKind.Information, category, "")];
    }

    internal void RemoveManualTag(TagCategory category)
    {
        EnsureManualCategory(category);

        foreach (var tag in Tags.Where(tag => tag.Kind == TagKind.Information && tag.Category == category))
        {
            tag.IsEnabled = false;
        }
    }

    internal static void EnsureManualCategory(TagCategory category)
    {
        if (!ManualCategories.Contains(category))
        {
            throw new InvalidTagCategoryException(category);
        }
    }

    internal void AddSaveTag(string promotionId, decimal price, decimal promotionalPrice)
    {
        var saveAmount = price - promotionalPrice;

        Tags = [.. Tags, new Tag(TagKind.Promotion, TagCategory.Save, promotionId, saveAmount)];
    }

    internal void AddFlashDealTag(string promotionId)
    {
        Tags = [.. Tags, new Tag(TagKind.Promotion, TagCategory.FlashDeal, promotionId)];
    }

    internal void DisableTags(string promotionId)
    {
        foreach (var tag in Tags.Where(t => t.PromotionId == promotionId))
        {
            tag.IsEnabled = false;
        }
    }
}
