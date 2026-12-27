using ProductDetails.Domain.Messaging;
using ProductDetails.Domain.Products;
using ProductDetails.Domain.Promotions;

namespace ProductDetails.Domain.Tests.Promotions;

internal sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakePromotionRepository : IPromotionRepository
{
    private sealed class Row(Promotion promotion)
    {
        public Promotion Promotion { get; set; } = promotion;
        public bool Published { get; set; }
        public bool Expired { get; set; }
    }

    private readonly List<Row> _rows = [];

    public IReadOnlyList<Promotion> Inserted => _rows.Select(r => r.Promotion).ToList();

    public Promotion Add(Promotion promotion, bool published = false)
    {
        promotion.PromotionId ??= $"promo-{_rows.Count + 1}";
        _rows.Add(new Row(promotion) { Published = published });
        return promotion;
    }

    public bool IsPublished(string promotionId) => _rows.Single(r => r.Promotion.PromotionId == promotionId).Published;

    public bool IsExpired(string promotionId) => _rows.Single(r => r.Promotion.PromotionId == promotionId).Expired;

    public Task<Promotion?> GetOverlappingPromotion(string stockcode, DateTimeOffset startDateUtc, DateTimeOffset endDateUtc, CancellationToken cancellationToken)
        => Task.FromResult(_rows.Select(r => r.Promotion)
            .FirstOrDefault(p => p.Stockcode == stockcode && startDateUtc < p.EndDateUtc && endDateUtc > p.StartDateUtc));

    public Task<IEnumerable<Promotion>> GetUnpublishedPromotionsAsync(CancellationToken cancellationToken)
        => Task.FromResult(_rows.Where(r => !r.Published).Select(r => r.Promotion));

    public Task<IEnumerable<Promotion>> GetAppliedPromotionsAsync(CancellationToken cancellationToken)
        => Task.FromResult(_rows.Where(r => r.Published && !r.Expired).Select(r => r.Promotion));

    public Task SetPublishedDateAsync(string promotionId, CancellationToken cancellationToken)
    {
        _rows.Single(r => r.Promotion.PromotionId == promotionId).Published = true;
        return Task.CompletedTask;
    }

    public Task SetPublishedExpiryAsync(string promotionId, CancellationToken cancellationToken)
    {
        _rows.Single(r => r.Promotion.PromotionId == promotionId).Expired = true;
        return Task.CompletedTask;
    }

    public Task EndAsync(string promotionId, DateTimeOffset endDateUtc, CancellationToken cancellationToken)
    {
        var row = _rows.SingleOrDefault(r => r.Promotion.PromotionId == promotionId && r.Promotion.EndDateUtc > endDateUtc);
        if (row is not null)
        {
            row.Promotion = row.Promotion with { EndDateUtc = endDateUtc };
        }

        return Task.CompletedTask;
    }

    public Task InsertAsync(Promotion promotion, CancellationToken cancellationToken)
    {
        Add(promotion);
        return Task.CompletedTask;
    }
}

internal sealed class FakeProductRepository : IProductRepository
{
    private readonly Dictionary<string, Product> _products = [];

    public void Add(Product product) => _products[product.Stockcode] = product;

    public Task<IEnumerable<Product>> GetAllAsync(CancellationToken cancellationToken)
        => Task.FromResult<IEnumerable<Product>>(_products.Values);

    public Task<IEnumerable<Product>> GetByStockcodeAsync(string[] stockcodes, CancellationToken cancellationToken)
        => Task.FromResult(stockcodes.Where(_products.ContainsKey).Select(s => _products[s]));

    public Task<Product?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken)
        => Task.FromResult(_products.GetValueOrDefault(stockcode));

    public Task InsertAsync(Product product, CancellationToken cancellationToken)
    {
        Add(product);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Product product, CancellationToken cancellationToken)
    {
        Add(product);
        return Task.CompletedTask;
    }
}

internal sealed class FakeBusPublisher : IBusPublisher
{
    public List<IBusMessage> Published { get; } = [];
    public bool IsDown { get; set; }

    public Task Publish<T>(T message) where T : class, IBusMessage
    {
        if (IsDown)
        {
            throw new InvalidOperationException("The broker is down.");
        }

        Published.Add(message);
        return Task.CompletedTask;
    }
}
