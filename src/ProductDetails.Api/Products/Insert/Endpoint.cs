using FastEndpoints;
using ProductDetails.Api.Realtime;
using ProductDetails.Domain.Products;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Products.Insert;

public class Endpoint(IProductRepository productRepository, IProductsChangedNotifier notifier) : Endpoint<Request>
{
    private readonly IProductRepository _productRepository = productRepository;
    private readonly IProductsChangedNotifier _notifier = notifier;

    public override void Configure()
    {
        Post("/products/insert");
        Policies(AuthConstants.AdminPolicy);
    }

    public override async Task HandleAsync(Request request, CancellationToken cancellationToken)
    {
        var product = new Product(request.Stockcode, request.Name, request.Description, request.Image, request.Price);

        await _productRepository.InsertAsync(product, cancellationToken);
        await _notifier.NotifyAsync(cancellationToken);

        await Send.OkAsync(cancellationToken);
    }
}
