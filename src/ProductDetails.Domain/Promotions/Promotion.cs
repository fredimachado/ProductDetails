namespace ProductDetails.Domain.Promotions;

public record Promotion(string Stockcode, decimal PromotionalPrice, DateTimeOffset StartDateUtc, DateTimeOffset EndDateUtc)
{
    public string? PromotionId { get; set; }

    /// <summary>The promotion's window covers <paramref name="nowUtc"/>: it should be on the product now.</summary>
    public bool IsRunningAt(DateTimeOffset nowUtc) => StartDateUtc <= nowUtc && nowUtc < EndDateUtc;

    public bool HasEndedAt(DateTimeOffset nowUtc) => EndDateUtc <= nowUtc;
}
