using FastEndpoints;
using FastEndpoints.Swagger;
using ProductDetails.Api.GraphQL;
using ProductDetails.Infrastructure;
using ProductDetails.Infrastructure.Auth;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddProductDetailsGraphQL()
                .AddInfrastructure(builder.Configuration)
                .AddRepositories();

builder.Services.AddAdminAuth(builder.Configuration)
                .AddAllowAllCors();

builder.Services.AddFastEndpoints()
                .SwaggerDocument();

var app = builder.Build();

app.MapDefaultEndpoints();

app.UseAllowAllCors();

app.MapGraphQL();

app.MapGet("/healthz", () => "Ok")
   .ExcludeFromDescription();

app.UseSwaggerGen()
   .UseAuthentication()
   .UseAuthorization()
   .UseFastEndpoints();


app.RunWithGraphQLCommands(args);
