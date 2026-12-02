using ProductDetails.Domain.Promotions;
using ProductDetails.Infrastructure;
using ProductDetails.Promotion.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration)
                .AddRepositories();

builder.AddRabbitMQClient("rabbitmq");

builder.Services.AddRabbitMqPublisher(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PromotionScheduler>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

host.Run();
