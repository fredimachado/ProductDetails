using MediatR;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;

namespace ProductDetails.Domain.Tags.Commands;

public sealed record AssignProductTagCommand(string Stockcode, TagCategory Category) : IRequest;

internal sealed class AssignProductTagCommandHandler(IProductRepository productRepository, ITagRepository tagRepository) : IRequestHandler<AssignProductTagCommand>
{
    private readonly IProductRepository _productRepository = productRepository;
    private readonly ITagRepository _tagRepository = tagRepository;

    public async Task Handle(AssignProductTagCommand request, CancellationToken cancellationToken)
    {
        ProductTag.EnsureManualCategory(request.Category);

        _ = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);

        var productTag = await _tagRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? new ProductTag(request.Stockcode, []);

        productTag.AssignManualTag(request.Category);

        await _tagRepository.SaveAsync(productTag, cancellationToken);
    }
}
