using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace ProductDetails.Infrastructure;

public static class CorsExtensions
{
    private const string AllowAllPolicy = "AllowAll";

    public static IServiceCollection AddAllowAllCors(this IServiceCollection services) =>
        services.AddCors(options =>
            options.AddPolicy(AllowAllPolicy,
                policy => policy.AllowAnyOrigin()
                                .AllowAnyMethod()
                                .AllowAnyHeader()));

    public static IApplicationBuilder UseAllowAllCors(this IApplicationBuilder app) =>
        app.UseCors(AllowAllPolicy);
}
