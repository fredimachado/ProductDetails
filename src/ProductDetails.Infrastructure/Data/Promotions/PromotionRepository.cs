using MongoDB.Entities;
using ProductDetails.Domain.Promotions;

namespace ProductDetails.Infrastructure.Data.Promotions;

internal class PromotionRepository : IPromotionRepository
{
    // Resolved per call: DB.Default is initialized by MongoDbInitializer when the host starts, which is after
    // endpoints/handlers may have been constructed.
    private static DB Db => DB.Default;

    public async Task<Promotion?> GetOverlappingPromotion(string stockcode, DateTimeOffset startDateUtc, DateTimeOffset endDateUtc, CancellationToken cancellationToken)
        => await Db.Find<PromotionEntity, Promotion>()
            .Match(p => p.Stockcode == stockcode && startDateUtc < p.EndDateUtc && endDateUtc > p.StartDateUtc)
            .Project(p => new Promotion(p.Stockcode, p.PromotionalPrice, p.StartDateUtc, p.EndDateUtc)
            {
                PromotionId = p.ID
            })
            .ExecuteFirstAsync(cancellationToken);

    // Time rules (has it started, has it ended) live in Promotion and PromotionScheduler, not in these queries.
    public async Task<IEnumerable<Promotion>> GetUnpublishedPromotionsAsync(CancellationToken cancellationToken)
    {
        return await Db.Find<PromotionEntity, Promotion>()
            .Match(p => p.PublishedDateUtc == null)
            .Sort(p => p.StartDateUtc, Order.Ascending)
            .Project(p => new Promotion(p.Stockcode, p.PromotionalPrice, p.StartDateUtc, p.EndDateUtc)
            {
                PromotionId = p.ID
            })
            .ExecuteAsync(cancellationToken);
    }

    public async Task<IEnumerable<Promotion>> GetAppliedPromotionsAsync(CancellationToken cancellationToken)
    {
        return await Db.Find<PromotionEntity, Promotion>()
            .Match(p => p.PublishedDateUtc != null && p.PublishedExpiry == null)
            .Sort(p => p.EndDateUtc, Order.Ascending)
            .Project(p => new Promotion(p.Stockcode, p.PromotionalPrice, p.StartDateUtc, p.EndDateUtc)
            {
                PromotionId = p.ID
            })
            .ExecuteAsync(cancellationToken);
    }

    public async Task SetPublishedDateAsync(string promotionId, CancellationToken cancellationToken)
    {
        await Db.Update<PromotionEntity>()
            .MatchID(promotionId)
            .Modify(p => p.PublishedDateUtc, DateTimeOffset.UtcNow)
            .ExecuteAsync(cancellationToken);
    }

    public async Task SetPublishedExpiryAsync(string promotionId, CancellationToken cancellationToken)
    {
        await Db.Update<PromotionEntity>()
            .MatchID(promotionId)
            .Modify(p => p.PublishedExpiry, true)
            .ExecuteAsync(cancellationToken);
    }

    public async Task EndAsync(string promotionId, DateTimeOffset endDateUtc, CancellationToken cancellationToken)
    {
        await Db.Update<PromotionEntity>()
            .Match(p => p.ID == promotionId && p.EndDateUtc > endDateUtc)
            .Modify(p => p.EndDateUtc, endDateUtc)
            .ExecuteAsync(cancellationToken);
    }

    public async Task InsertAsync(Promotion promotion, CancellationToken cancellationToken)
    {
        var entity = new PromotionEntity(promotion.Stockcode, promotion.PromotionalPrice, promotion.StartDateUtc, promotion.EndDateUtc);

        await Db.InsertAsync(entity, cancellation: cancellationToken);
    }
}
