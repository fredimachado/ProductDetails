using MediatR;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;

namespace ProductDetails.Domain.Tags.Commands;

public sealed record RemoveProductTagCommand(string Stockcode, TagCategory Category) : IRequest;

internal sealed class RemoveProductTagCommandHandler(IProductRepository productRepository, ITagRepository tagRepository) : IRequestHandler<RemoveProductTagCommand>
{
    private readonly IProductRepository _productRepository = productRepository;
    private readonly ITagRepository _tagRepository = tagRepository;

    public async Task Handle(RemoveProductTagCommand request, CancellationToken cancellationToken)
    {
        ProductTag.EnsureManualCategory(request.Category);

        _ = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);

        var productTag = await _tagRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken);
        if (productTag == null)
        {
            return;
        }

        productTag.RemoveManualTag(request.Category);

        await _tagRepository.SaveAsync(productTag, cancellationToken);
    }
}
