using Microsoft.AspNetCore.SignalR;

namespace ProductDetails.Api.Realtime;

public sealed class ProductsChangedNotifier(IHubContext<ProductsHub> hub) : IProductsChangedNotifier
{
    public Task NotifyAsync(CancellationToken cancellationToken = default) =>
        hub.Clients.All.SendAsync(ProductsHub.ProductsChanged, cancellationToken);
}
