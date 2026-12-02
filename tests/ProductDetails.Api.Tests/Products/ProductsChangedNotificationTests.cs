using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FastEndpoints;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ProductDetails.Api.Realtime;
using ProductDetails.Api.Tests.Auth;
using ProductDetails.Domain.Products;
using ProductDetails.Infrastructure;
using ProductDetails.Infrastructure.Auth;
using ProductRequest = ProductDetails.Api.Products.Update.Request;
using TagRequest = ProductDetails.Api.Products.Tags.Request;

namespace ProductDetails.Api.Tests.Products;

public class ProductsChangedNotificationTests
{
    private const string InsertRoute = "/products/insert";
    private const string UpdateRoute = "/products/update";
    private const string AssignRoute = "/products/tags/assign";
    private const string RemoveRoute = "/products/tags/remove";

    [Theory]
    [InlineData(InsertRoute)]
    [InlineData(UpdateRoute)]
    [InlineData(AssignRoute)]
    [InlineData(RemoveRoute)]
    public async Task AdminWrite_Succeeds_NotifiesOnce(string route)
    {
        var notifier = new RecordingNotifier();
        await using var app = await StartHostAsync(notifier);
        using var client = app.GetTestClient();
        Authorize(client, app);
        object body = route switch
        {
            InsertRoute => new ProductRequest("MG-002", "Guitar Strings", "Light gauge strings", "bendys", 12m),
            UpdateRoute => new ProductRequest("MG-001", "Instrument Cable", "Shielded 3m cable", "cable", 22m),
            _ => new TagRequest("MG-001", "New")
        };

        using var response = await client.PostAsJsonAsync(route, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, notifier.Count);
    }

    [Theory]
    [InlineData(InsertRoute, "MG-002", true, HttpStatusCode.BadRequest)]
    [InlineData(AssignRoute, "MG-001", true, HttpStatusCode.BadRequest)]
    [InlineData(UpdateRoute, "ZZ-999", true, HttpStatusCode.BadRequest)]
    [InlineData(UpdateRoute, "MG-001", false, HttpStatusCode.Unauthorized)]
    public async Task AdminWrite_Fails_DoesNotNotify(string route, string stockcode, bool authorized, HttpStatusCode statusCode)
    {
        var notifier = new RecordingNotifier();
        await using var app = await StartHostAsync(notifier);
        using var client = app.GetTestClient();
        if (authorized)
        {
            Authorize(client, app);
        }

        object body = route switch
        {
            InsertRoute => new ProductRequest(stockcode, "X", "Light gauge strings", "bendys", 12m),
            UpdateRoute => new ProductRequest(stockcode, "Instrument Cable", "Shielded 3m cable", "cable", 22m),
            _ => new TagRequest(stockcode, "Save")
        };

        using var response = await client.PostAsJsonAsync(route, body);

        Assert.Equal(statusCode, response.StatusCode);
        Assert.Equal(0, notifier.Count);
    }

    [Fact]
    public async Task ProductsChangedNotifier_SendsEventToAllClients()
    {
        var client = new RecordingClientProxy();
        var notifier = new ProductsChangedNotifier(new StubHubContext(new StubHubClients(client)));

        await notifier.NotifyAsync();

        var sent = Assert.Single(client.Sent);
        Assert.Equal("ProductsChanged", sent.Method);
        Assert.Empty(sent.Args);
    }

    private static void Authorize(HttpClient client, WebApplication app)
    {
        var token = app.Services.GetRequiredService<AdminTokenIssuer>().Issue();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
    }

    private static async Task<WebApplication> StartHostAsync(RecordingNotifier notifier)
    {
        const string productsNamespace = "ProductDetails.Api.Products";
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TimeProvider>(new SettableTimeProvider(TestHosts.IssuedAt));
        builder.Services.AddAdminAuth(TestHosts.Config());
        builder.Services.AddSingleton<IMediator, TagEndpointAuthTests.StubMediator>();
        builder.Services.AddSingleton<IProductRepository, InMemoryProductRepository>();
        builder.Services.AddSingleton<IProductsChangedNotifier>(notifier);
        builder.Services.AddFastEndpoints(options =>
        {
            options.DisableAutoDiscovery = true;
            options.Assemblies = [typeof(ProductRequest).Assembly];
            options.Filter = type => type.Namespace == productsNamespace
                || type.Namespace?.StartsWith(productsNamespace + ".", StringComparison.Ordinal) == true;
        });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseExceptionHandler(useGenericReason: false);
        app.UseFastEndpoints();

        await app.StartAsync();
        return app;
    }

    internal sealed class RecordingNotifier : IProductsChangedNotifier
    {
        public int Count { get; private set; }

        public Task NotifyAsync(CancellationToken cancellationToken = default)
        {
            Count++;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryProductRepository : IProductRepository
    {
        private readonly Dictionary<string, Product> _products = new()
        {
            ["MG-001"] = new Product("MG-001", "Instrument Cable", "Shielded 3m cable", "cable", 20.50m)
        };

        public Task<Product?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken) =>
            Task.FromResult(_products.GetValueOrDefault(stockcode));

        public Task InsertAsync(Product product, CancellationToken cancellationToken)
        {
            _products.Add(product.Stockcode, product);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(Product product, CancellationToken cancellationToken)
        {
            _products[product.Stockcode] = product;
            return Task.CompletedTask;
        }

        public Task<IEnumerable<Product>> GetAllAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IEnumerable<Product>> GetByStockcodeAsync(string[] stockcodes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubHubContext(IHubClients clients) : IHubContext<ProductsHub>
    {
        public IHubClients Clients { get; } = clients;
        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class StubHubClients(IClientProxy all) : IHubClients
    {
        public IClientProxy All { get; } = all;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
        public IClientProxy Client(string connectionId) => throw new NotSupportedException();
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => throw new NotSupportedException();
        public IClientProxy Group(string groupName) => throw new NotSupportedException();
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => throw new NotSupportedException();
        public IClientProxy User(string userId) => throw new NotSupportedException();
        public IClientProxy Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();
    }

    private sealed class RecordingClientProxy : IClientProxy
    {
        public List<(string Method, object?[] Args)> Sent { get; } = [];

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            Sent.Add((method, args));
            return Task.CompletedTask;
        }
    }
}
