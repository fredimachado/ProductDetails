using FastEndpoints;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Products.Update;

public class Endpoint(IProductRepository productRepository) : Endpoint<Request>
{
    private readonly IProductRepository _productRepository = productRepository;

    public override void Configure()
    {
        Post("/products/update");
        Policies(AuthConstants.AdminPolicy);
    }

    public override async Task HandleAsync(Request request, CancellationToken cancellationToken)
    {
        var existing = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);
        var revised = existing.Revise(request.Name, request.Description, request.Image, request.Price);

        await _productRepository.UpdateAsync(revised, cancellationToken);

        await Send.OkAsync(cancellationToken);
    }
}
