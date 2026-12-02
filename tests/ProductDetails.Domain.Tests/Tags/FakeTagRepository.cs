using ProductDetails.Domain.Tags;

namespace ProductDetails.Domain.Tests.Tags;

internal sealed class FakeTagRepository : ITagRepository
{
    private readonly Dictionary<string, ProductTag> _products = [];

    public ProductTag? Saved { get; private set; }
    public int SaveCount { get; private set; }

    public void Add(ProductTag productTag) => _products[productTag.Stockcode] = productTag;

    public Task<ProductTag?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken)
    {
        var productTag = _products.GetValueOrDefault(stockcode);
        return Task.FromResult(productTag is null ? null : CopyEnabledTags(productTag));
    }

    public Task<IEnumerable<ProductTag>> GetByStockcodeAsync(string[] stockcodes, CancellationToken cancellationToken)
        => Task.FromResult(stockcodes.Where(_products.ContainsKey).Select(stockcode => CopyEnabledTags(_products[stockcode])));

    public Task SaveAsync(ProductTag productTag, CancellationToken cancellationToken)
    {
        Saved = productTag;
        SaveCount++;
        Add(productTag);
        return Task.CompletedTask;
    }

    private static ProductTag CopyEnabledTags(ProductTag productTag)
        => new(productTag.Stockcode, productTag.Tags.Where(tag => tag.IsEnabled).Select(tag => tag with { }).ToArray());
}
