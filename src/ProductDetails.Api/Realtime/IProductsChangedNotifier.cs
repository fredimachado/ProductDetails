namespace ProductDetails.Api.Realtime;

public interface IProductsChangedNotifier
{
    Task NotifyAsync(CancellationToken cancellationToken = default);
}
