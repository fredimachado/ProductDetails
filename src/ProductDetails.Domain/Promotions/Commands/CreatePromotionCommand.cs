using MediatR;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;

namespace ProductDetails.Domain.Promotions.Commands;

public sealed record CreatePromotionCommand(string Stockcode, decimal PromotionalPrice, DateTimeOffset StartDateUtc, DateTimeOffset EndDateUtc) : IRequest;

public sealed class CreatePromotionCommandHandler(
    IPromotionRepository promotionRepository,
    IProductRepository productRepository,
    TimeProvider timeProvider) : IRequestHandler<CreatePromotionCommand>
{
    private readonly IPromotionRepository _promotionRepository = promotionRepository;
    private readonly IProductRepository _productRepository = productRepository;
    private readonly TimeProvider _timeProvider = timeProvider;

    public async Task Handle(CreatePromotionCommand request, CancellationToken cancellationToken)
    {
        var overlappingPromotion = await _promotionRepository.GetOverlappingPromotion(
            request.Stockcode,
            request.StartDateUtc,
            request.EndDateUtc,
            cancellationToken);

        if (overlappingPromotion != null)
        {
            throw new OverlappingPromotionException(
                overlappingPromotion.PromotionId!,
                request.Stockcode,
                request.StartDateUtc,
                request.EndDateUtc);
        }

        var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);

        // A promotion that would apply right away cannot stack on a sale already running. A later one is fine:
        // the overlap check above makes sure the running sale has ended by then.
        if (product.WasPrice is { } wasPrice && request.StartDateUtc <= _timeProvider.GetUtcNow())
        {
            throw new ProductAlreadyOnSaleException(request.Stockcode, product.Price, wasPrice);
        }

        var regularPrice = product.WasPrice ?? product.Price;
        if (request.PromotionalPrice >= regularPrice)
        {
            throw new PromotionalPriceTooHighException(request.Stockcode, request.PromotionalPrice, regularPrice);
        }

        var promotion = new Promotion(request.Stockcode, request.PromotionalPrice, request.StartDateUtc, request.EndDateUtc);

        await _promotionRepository.InsertAsync(promotion, cancellationToken);
    }
}
