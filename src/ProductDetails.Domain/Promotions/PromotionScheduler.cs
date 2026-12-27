using Microsoft.Extensions.Logging;
using ProductDetails.Domain.Messages;
using ProductDetails.Domain.Messaging;
using ProductDetails.Domain.Products;

namespace ProductDetails.Domain.Promotions;

public sealed class PromotionScheduler(
    IPromotionRepository promotionRepository,
    IProductRepository productRepository,
    IBusPublisher publisher,
    ILogger<PromotionScheduler> logger)
{
    public async Task RunAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        await PublishExpiredPromotions(nowUtc, cancellationToken);
        await PublishStartedPromotions(nowUtc, cancellationToken);
    }

    private async Task PublishExpiredPromotions(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var applied = await promotionRepository.GetAppliedPromotionsAsync(cancellationToken);

        foreach (var promotion in applied.Where(p => p.HasEndedAt(nowUtc)))
        {
            logger.LogInformation("Publishing expired promotion: {@Promotion}", promotion);

            // Publish first: if marking fails, the next pass publishes again. The other order would lose the message.
            await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
            await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
        }
    }

    private async Task PublishStartedPromotions(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var unpublished = await promotionRepository.GetUnpublishedPromotionsAsync(cancellationToken);

        foreach (var promotion in unpublished.Where(p => p.StartDateUtc <= nowUtc))
        {
            var product = await productRepository.GetByStockcodeAsync(promotion.Stockcode, cancellationToken);
            if (product == null)
            {
                logger.LogWarning("Product with stockcode {Stockcode} not found", promotion.Stockcode);
                continue;
            }

            // An earlier pass published it and failed to mark it. Without the mark, the sale would never expire.
            if (product.PromotionId == promotion.PromotionId)
            {
                await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
                continue;
            }

            // A promotion that ended before it was ever applied (the worker was down) stays unapplied.
            if (promotion.HasEndedAt(nowUtc))
            {
                continue;
            }

            // Wait while another sale is running (usually the previous promotion's expiry is still being processed).
            // Publishing now would reach the tagging worker even though the product worker refuses to stack the sale.
            if (product.WasPrice is not null)
            {
                logger.LogInformation("Promotion {PromotionId} waits: product {Stockcode} is still on sale (promotion {AppliedPromotionId})",
                    promotion.PromotionId, promotion.Stockcode, product.PromotionId);
                continue;
            }

            logger.LogInformation("Publishing promotion: {@Promotion}", promotion);

            await publisher.Publish(new ProductPromotionMessage(
                promotion.PromotionId!,
                promotion.Stockcode,
                product.Price,
                promotion.PromotionalPrice,
                promotion.EndDateUtc));
            await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
        }
    }
}
