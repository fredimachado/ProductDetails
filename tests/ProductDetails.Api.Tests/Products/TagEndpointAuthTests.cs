using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FastEndpoints;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ProductDetails.Api.Realtime;
using ProductDetails.Api.Tests.Auth;
using ProductDetails.Domain.Tags;
using ProductDetails.Domain.Tags.Commands;
using ProductDetails.Infrastructure.Auth;
using TagRequest = ProductDetails.Api.Products.Tags.Request;

namespace ProductDetails.Api.Tests.Products;

public class TagEndpointAuthTests
{
    private const string AssignRoute = "/products/tags/assign";
    private const string RemoveRoute = "/products/tags/remove";

    [Theory]
    [InlineData(AssignRoute)]
    [InlineData(RemoveRoute)]
    public async Task Post_WithoutToken_RequiresAdminPolicy(string route)
    {
        await using var app = await StartHostAsync(new StubMediator());
        using var client = app.GetTestClient();
        using var response = await client.PostAsJsonAsync(route, new { stockcode = "MG-001", category = "New" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(endpoint => endpoint.RoutePattern.RawText == route);

        // FastEndpoints can challenge anonymous requests through its default policy too.
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Should()
            .Contain(data => data.Policy == AuthConstants.AdminPolicy);
    }

    [Theory]
    [InlineData(AssignRoute, typeof(AssignProductTagCommand))]
    [InlineData(RemoveRoute, typeof(RemoveProductTagCommand))]
    public async Task Post_WithAdminToken_DispatchesCommand(string route, Type commandType)
    {
        var mediator = new StubMediator();
        await using var app = await StartHostAsync(mediator);
        using var client = app.GetTestClient();
        var token = app.Services.GetRequiredService<AdminTokenIssuer>().Issue();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

        using var response = await client.PostAsJsonAsync(route, new { stockcode = "MG-001", category = "New" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Assert.IsType(commandType, mediator.Sent);
        mediator.Sent.Should().BeOneOf(
            new AssignProductTagCommand("MG-001", TagCategory.New),
            new RemoveProductTagCommand("MG-001", TagCategory.New));
    }

    private static async Task<WebApplication> StartHostAsync(IMediator mediator)
    {
        var tagsNamespace = typeof(TagRequest).Namespace;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TimeProvider>(new SettableTimeProvider(TestHosts.IssuedAt));
        builder.Services.AddAdminAuth(TestHosts.Config());
        builder.Services.AddSingleton(mediator);
        builder.Services.AddSingleton<IProductsChangedNotifier, ProductsChangedNotificationTests.RecordingNotifier>();
        builder.Services.AddFastEndpoints(options =>
        {
            options.DisableAutoDiscovery = true;
            options.Assemblies = [typeof(TagRequest).Assembly];
            options.Filter = type => type.Namespace == tagsNamespace
                || type.Namespace?.StartsWith(tagsNamespace + ".", StringComparison.Ordinal) == true;
        });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseFastEndpoints();

        await app.StartAsync();
        return app;
    }

    internal sealed class StubMediator : IMediator
    {
        public IRequest? Sent { get; private set; }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest
        {
            Sent = request;
            return Task.CompletedTask;
        }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task Publish(object notification, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification
            => throw new NotSupportedException();
    }
}
