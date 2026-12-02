using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Messages;
using ProductDetails.Domain.Products;
using ProductDetails.Domain.Promotions;
using ProductDetails.Domain.Promotions.Commands;

namespace ProductDetails.Domain.Tests.Promotions;

public class StopPromotionCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OriginalEnd = Now.AddDays(3);

    private readonly FakePromotionRepository _promotions = new();
    private readonly FakeProductRepository _products = new();
    private readonly FakeTimeProvider _timeProvider = new(Now);
    private readonly StopPromotionCommandHandler _handler;

    public StopPromotionCommandHandlerTests()
    {
        _promotions.Add(new Promotion("MG-002", 80m, Now.AddMinutes(-5), OriginalEnd) { PromotionId = "promo-2" }, published: true);
        _promotions.Add(new Promotion("MG-001", 80m, Now.AddMinutes(-5), OriginalEnd) { PromotionId = "promo-1" }, published: true);
        _handler = new StopPromotionCommandHandler(_promotions, _products, _timeProvider);
    }

    [Fact]
    public async Task Handle_ProductOnSale_EndsItsPromotionNow()
    {
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m, promotionId: "promo-1"));

        await _handler.Handle(new StopPromotionCommand("MG-001"), CancellationToken.None);

        _promotions.Inserted.Single(p => p.PromotionId == "promo-1").EndDateUtc.Should().Be(Now);
        _promotions.Inserted.Single(p => p.PromotionId == "promo-2").EndDateUtc.Should().Be(OriginalEnd);
    }

    [Fact]
    public async Task Handle_StoppedTwice_KeepsTheFirstStopTime()
    {
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m, promotionId: "promo-1"));
        var command = new StopPromotionCommand("MG-001");

        await _handler.Handle(command, CancellationToken.None);
        _timeProvider.Now = Now.AddSeconds(2);
        await _handler.Handle(command, CancellationToken.None);

        _promotions.Inserted.Single(p => p.PromotionId == "promo-1").EndDateUtc.Should().Be(Now);
    }

    [Fact]
    public async Task Handle_StoppedPromotion_IsExpiredByTheSchedulerAtThatTime()
    {
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m, promotionId: "promo-1"));
        var publisher = new FakeBusPublisher();
        var scheduler = new PromotionScheduler(_promotions, _products, publisher, NullLogger<PromotionScheduler>.Instance);

        await _handler.Handle(new StopPromotionCommand("MG-001"), CancellationToken.None);
        await scheduler.RunAsync(Now, CancellationToken.None);

        publisher.Published.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new ProductPromotionExpiredMessage("promo-1", "MG-001"));
    }

    [Fact]
    public async Task Handle_ProductNotOnSale_ThrowsAndChangesNothing()
    {
        _products.Add(new Product("MG-001", "name", "description", "image", price: 100m));
        var before = _promotions.Inserted;

        var act = () => _handler.Handle(new StopPromotionCommand("MG-001"), CancellationToken.None);

        await act.Should().ThrowAsync<ProductNotOnSaleException>();
        _promotions.Inserted.Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task Handle_UnknownProduct_ThrowsProductNotFound()
    {
        var act = () => _handler.Handle(new StopPromotionCommand("ZZ-999"), CancellationToken.None);

        await act.Should().ThrowAsync<ProductNotFoundException>();
    }
}
