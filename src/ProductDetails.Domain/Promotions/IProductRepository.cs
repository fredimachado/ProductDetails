namespace ProductDetails.Domain.Promotions;

public interface IPromotionRepository
{
    Task<Promotion?> GetOverlappingPromotion(string stockcode, DateTimeOffset startDateUtc, DateTimeOffset endDateUtc, CancellationToken cancellationToken);

    /// <summary>Promotions not yet applied to their product, including ones that start in the future.</summary>
    Task<IEnumerable<Promotion>> GetUnpublishedPromotionsAsync(CancellationToken cancellationToken);

    /// <summary>Promotions applied to their product and not yet reverted, including ones that have not ended.</summary>
    Task<IEnumerable<Promotion>> GetAppliedPromotionsAsync(CancellationToken cancellationToken);

    Task SetPublishedDateAsync(string promotionId, CancellationToken cancellationToken);
    Task SetPublishedExpiryAsync(string promotionId, CancellationToken cancellationToken);
    Task InsertAsync(Promotion promotion, CancellationToken cancellationToken);
}
