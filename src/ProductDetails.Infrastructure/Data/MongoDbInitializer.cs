using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using MongoDB.Entities;

namespace ProductDetails.Infrastructure.Data;

/// <summary>
/// Initializes <see cref="DB.Default"/> during host startup, before the server and message consumers start.
/// </summary>
internal sealed class MongoDbInitializer(MongoClientSettings clientSettings) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
        => await DB.InitAsync("ProductDetails", clientSettings);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
