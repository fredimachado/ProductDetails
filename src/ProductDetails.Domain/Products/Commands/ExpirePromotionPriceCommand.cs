using MediatR;
using Microsoft.Extensions.Logging;
using ProductDetails.Domain.Exceptions;

namespace ProductDetails.Domain.Products.Commands;

public sealed record ExpirePromotionPriceCommand(string PromotionId, string Stockcode) : IRequest;

internal sealed class ExpirePromotionPriceCommandHandler(IProductRepository productRepository, ILogger<ExpirePromotionPriceCommandHandler> logger) : IRequestHandler<ExpirePromotionPriceCommand>
{
    private readonly IProductRepository _productRepository = productRepository;

    public async Task Handle(ExpirePromotionPriceCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);

        if (!product.DisablePromotionalPrice(request.PromotionId))
        {
            logger.LogWarning("Promotion {PromotionId} expired but product {Stockcode} is on promotion {AppliedPromotionId}; leaving its price as it is.",
                request.PromotionId, request.Stockcode, product.PromotionId);
            return;
        }

        await _productRepository.UpdateAsync(product, cancellationToken);
    }
}
