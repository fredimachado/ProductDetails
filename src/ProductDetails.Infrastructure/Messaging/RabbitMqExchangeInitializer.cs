using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace ProductDetails.Infrastructure.Messaging;

internal sealed class RabbitMqExchangeInitializer(IConnection connection, IOptions<RabbitMqSettings> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await RabbitMqHelper.DeclareExchangeAsync(channel, ExchangeNameProvider.Get(options.Value.ExchangeName), cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
