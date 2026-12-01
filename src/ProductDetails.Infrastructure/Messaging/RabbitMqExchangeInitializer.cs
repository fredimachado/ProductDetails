using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace ProductDetails.Infrastructure.Messaging;

internal sealed class RabbitMqExchangeInitializer(IConnection connection, IOptions<RabbitMqSettings> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(exchange: ExchangeNameProvider.Get(options.Value.ExchangeName),
                                           type: ExchangeType.Topic,
                                           durable: true,
                                           autoDelete: false,
                                           cancellationToken: cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
