using Microsoft.AspNetCore.SignalR;

namespace ProductDetails.Api.Realtime;

public sealed class ProductsHub : Hub
{
    public const string ProductsChanged = "ProductsChanged";
}
