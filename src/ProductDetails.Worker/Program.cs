using MediatR;
using ProductDetails.Domain.Messages;
using ProductDetails.Domain.Messaging;
using ProductDetails.Domain.Products.Commands;
using ProductDetails.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration)
                .AddRepositories()
                .AddMediatR<AddPromotionPriceCommand>();

builder.AddRabbitMQClient("rabbitmq");

builder.Services.AddRabbitMqPublisher(builder.Configuration);
builder.Services.AddRabbitMqConsumerService(builder.Configuration);

var host = builder.Build();

host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       await mediator.Send(new AddPromotionPriceCommand(
           message.PromotionId,
           message.Stockcode,
           message.Price,
           message.PromotionalPrice));
       await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
   })
   .Subscribe<ProductPromotionExpiredMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       await mediator.Send(new ExpirePromotionPriceCommand(message.PromotionId, message.Stockcode));
       await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
   });

host.Run();
