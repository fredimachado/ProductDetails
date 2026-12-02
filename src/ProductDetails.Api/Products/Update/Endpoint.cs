using FastEndpoints;
using ProductDetails.Api.Realtime;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Products.Update;

public class Endpoint(IProductRepository productRepository, IProductsChangedNotifier notifier) : Endpoint<Request>
{
    private readonly IProductRepository _productRepository = productRepository;
    private readonly IProductsChangedNotifier _notifier = notifier;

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
        await _notifier.NotifyAsync(cancellationToken);

        await Send.OkAsync(cancellationToken);
    }
}
