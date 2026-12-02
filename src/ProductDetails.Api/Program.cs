using FastEndpoints;
using FastEndpoints.Swagger;
using ProductDetails.Api.Auth.Login;
using ProductDetails.Api.GraphQL;
using ProductDetails.Api.Realtime;
using ProductDetails.Domain.Tags.Commands;
using ProductDetails.Infrastructure;
using ProductDetails.Infrastructure.Auth;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddProductDetailsGraphQL()
                .AddInfrastructure(builder.Configuration)
                .AddRepositories()
                .AddMediatR<AssignProductTagCommand>();

builder.Services.AddAdminAuth(builder.Configuration)
                .AddLoginRateLimit()
                .AddAllowAllCors();

builder.Services.AddFastEndpoints()
                .SwaggerDocument();

builder.Services.AddSignalR();
builder.Services.AddSingleton<IProductsChangedNotifier, ProductsChangedNotifier>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.UseAllowAllCors();

app.MapHub<ProductsHub>("/hubs/products");
app.MapGraphQL();

app.MapGet("/healthz", () => "Ok")
   .ExcludeFromDescription();

app.UseSwaggerGen()
   .UseRateLimiter()
   .UseAuthentication()
   .UseAuthorization()
   .UseExceptionHandler(useGenericReason: app.Environment.IsProduction())
   .UseFastEndpoints();


app.RunWithGraphQLCommands(args);
