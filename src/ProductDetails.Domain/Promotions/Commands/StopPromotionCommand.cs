using MediatR;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;

namespace ProductDetails.Domain.Promotions.Commands;

public sealed record StopPromotionCommand(string Stockcode) : IRequest;

public sealed class StopPromotionCommandHandler(
    IPromotionRepository promotionRepository,
    IProductRepository productRepository,
    TimeProvider timeProvider) : IRequestHandler<StopPromotionCommand>
{
    private readonly IPromotionRepository _promotionRepository = promotionRepository;
    private readonly IProductRepository _productRepository = productRepository;
    private readonly TimeProvider _timeProvider = timeProvider;

    public async Task Handle(StopPromotionCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);

        if (product.PromotionId is not { } promotionId)
        {
            throw new ProductNotOnSaleException(request.Stockcode);
        }

        // PromotionScheduler expires promotions whose end has passed.
        await _promotionRepository.EndAsync(promotionId, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
