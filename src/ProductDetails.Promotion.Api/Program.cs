using FastEndpoints;
using FastEndpoints.Swagger;
using ProductDetails.Domain.Promotions.Commands;
using ProductDetails.Infrastructure;
using ProductDetails.Infrastructure.Auth;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration)
                .AddRepositories()
                .AddMediatR<CreatePromotionCommand>();

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddAdminAuth(builder.Configuration)
                .AddAllowAllCors();

builder.Services.AddFastEndpoints()
                .SwaggerDocument();

var app = builder.Build();

app.MapDefaultEndpoints();

app.UseAllowAllCors();

app.MapGet("/healthz", () => "Ok")
   .ExcludeFromDescription();

app.UseSwaggerGen()
   .UseAuthentication()
   .UseAuthorization()
   .UseExceptionHandler(useGenericReason: app.Environment.IsProduction())
   .UseFastEndpoints();

app.Run();
