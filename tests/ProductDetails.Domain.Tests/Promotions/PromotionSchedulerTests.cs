using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ProductDetails.Domain.Messages;
using ProductDetails.Domain.Products;
using ProductDetails.Domain.Promotions;

namespace ProductDetails.Domain.Tests.Promotions;

public class PromotionSchedulerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakePromotionRepository _promotions = new();
    private readonly FakeProductRepository _products = new();
    private readonly FakeBusPublisher _publisher = new();
    private readonly PromotionScheduler _scheduler;

    public PromotionSchedulerTests()
    {
        _products.Add(new Product("MG-001", "name", "description", "image", price: 100m));
        _scheduler = new PromotionScheduler(_promotions, _products, _publisher, NullLogger<PromotionScheduler>.Instance);
    }

    [Fact]
    public async Task RunAsync_PromotionStartingInTheFuture_IsNotAppliedYet()
    {
        var promotion = _promotions.Add(new Promotion("MG-001", 80m, Now.AddMinutes(2), Now.AddDays(1)));

        await _scheduler.RunAsync(Now, CancellationToken.None);

        _publisher.Published.Should().BeEmpty();
        _promotions.IsPublished(promotion.PromotionId!).Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_PromotionWhoseStartHasArrived_IsApplied()
    {
        var promotion = _promotions.Add(new Promotion("MG-001", 80m, Now.AddMinutes(2), Now.AddDays(1)));
        await _scheduler.RunAsync(Now, CancellationToken.None);

        await _scheduler.RunAsync(Now.AddMinutes(2), CancellationToken.None);

        _publisher.Published.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new ProductPromotionMessage(promotion.PromotionId!, "MG-001", 100m, 80m, Now.AddDays(1)));
        _promotions.IsPublished(promotion.PromotionId!).Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_AppliedPromotion_IsRevertedOnlyWhenItEnds()
    {
        var promotion = _promotions.Add(new Promotion("MG-001", 80m, Now.AddMinutes(-5), Now.AddMinutes(5)));
        await _scheduler.RunAsync(Now, CancellationToken.None);
        _publisher.Published.Clear();

        await _scheduler.RunAsync(Now.AddMinutes(4), CancellationToken.None);
        _publisher.Published.Should().BeEmpty();

        await _scheduler.RunAsync(Now.AddMinutes(5), CancellationToken.None);
        _publisher.Published.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new ProductPromotionExpiredMessage(promotion.PromotionId!, "MG-001"));
        _promotions.IsExpired(promotion.PromotionId!).Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_ProductStillOnSale_WaitsUntilTheSaleIsOver()
    {
        // Back-to-back promotions: the previous one's expiry is published but not yet processed by the product worker.
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m, promotionId: "promo-old"));
        var promotion = _promotions.Add(new Promotion("MG-001", 70m, Now.AddMinutes(-1), Now.AddDays(1)));

        await _scheduler.RunAsync(Now, CancellationToken.None);

        _publisher.Published.Should().BeEmpty();
        _promotions.IsPublished(promotion.PromotionId!).Should().BeFalse();

        _products.Add(new Product("MG-001", "name", "description", "image", price: 100m));
        await _scheduler.RunAsync(Now.AddSeconds(10), CancellationToken.None);

        _publisher.Published.Should().ContainSingle().Which.Should().BeOfType<ProductPromotionMessage>();
        _promotions.IsPublished(promotion.PromotionId!).Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_BrokerDown_PublishesOnTheNextPass()
    {
        var promotion = _promotions.Add(new Promotion("MG-001", 80m, Now.AddMinutes(-1), Now.AddMinutes(5)));

        _publisher.IsDown = true;
        await _scheduler.Awaiting(s => s.RunAsync(Now, CancellationToken.None)).Should().ThrowAsync<InvalidOperationException>();
        _promotions.IsPublished(promotion.PromotionId!).Should().BeFalse();

        _publisher.IsDown = false;
        await _scheduler.RunAsync(Now.AddSeconds(10), CancellationToken.None);
        _publisher.Published.Should().ContainSingle().Which.Should().BeOfType<ProductPromotionMessage>();

        _publisher.IsDown = true;
        await _scheduler.Awaiting(s => s.RunAsync(Now.AddMinutes(5), CancellationToken.None)).Should().ThrowAsync<InvalidOperationException>();
        _promotions.IsExpired(promotion.PromotionId!).Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task RunAsync_SaleAppliedButPromotionNotMarked_IsMarkedWithoutPublishingAgain(int endsInMinutes)
    {
        var promotion = _promotions.Add(new Promotion("MG-001", 80m, Now.AddMinutes(-5), Now.AddMinutes(endsInMinutes)));
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m, promotionId: promotion.PromotionId));

        await _scheduler.RunAsync(Now, CancellationToken.None);

        _publisher.Published.Should().BeEmpty();
        _promotions.IsPublished(promotion.PromotionId!).Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_PromotionThatEndedBeforeItWasApplied_IsNeverAppliedOrReverted()
    {
        var promotion = _promotions.Add(new Promotion("MG-001", 80m, Now.AddMinutes(-10), Now.AddMinutes(-1)));

        await _scheduler.RunAsync(Now, CancellationToken.None);

        _publisher.Published.Should().BeEmpty();
        _promotions.IsPublished(promotion.PromotionId!).Should().BeFalse();
    }
}
