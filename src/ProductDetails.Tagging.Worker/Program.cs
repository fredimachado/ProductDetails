using MediatR;
using ProductDetails.Domain.Messages;
using ProductDetails.Domain.Messaging;
using ProductDetails.Domain.Tags.Commands;
using ProductDetails.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration)
                .AddRepositories()
                .AddMediatR<AddPromotionTagsCommand>();

builder.AddRabbitMQClient("rabbitmq");

builder.Services.AddRabbitMqPublisher(builder.Configuration);
builder.Services.AddRabbitMqConsumerService(builder.Configuration);

var host = builder.Build();

host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       await mediator.Send(new AddPromotionTagsCommand(
           message.PromotionId,
           message.Stockcode,
           message.Price,
           message.PromotionalPrice,
           message.EndDate));
       await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
   })
   .Subscribe<ProductPromotionExpiredMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       await mediator.Send(new ExpirePromotionTagsCommand(message.PromotionId, message.Stockcode));
       await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
   });

host.Run();
