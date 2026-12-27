using FluentAssertions;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;
using ProductDetails.Domain.Promotions;
using ProductDetails.Domain.Promotions.Commands;

namespace ProductDetails.Domain.Tests.Promotions;

public class CreatePromotionCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakePromotionRepository _promotions = new();
    private readonly FakeProductRepository _products = new();
    private readonly CreatePromotionCommandHandler _handler;

    public CreatePromotionCommandHandlerTests()
    {
        _handler = new CreatePromotionCommandHandler(_promotions, _products, new FakeTimeProvider(Now));
    }

    [Fact]
    public async Task Handle_ProductOnSale_PromotionStartingNow_ThrowsAndInsertsNothing()
    {
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m));

        var act = () => _handler.Handle(new CreatePromotionCommand("MG-001", 70m, Now, Now.AddDays(1)), CancellationToken.None);

        await act.Should().ThrowAsync<ProductAlreadyOnSaleException>();
        _promotions.Inserted.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ProductOnSale_PromotionStartingLater_IsInserted()
    {
        // Its current sale ends before this one starts; the overlap check guards the timing.
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m));

        await _handler.Handle(new CreatePromotionCommand("MG-001", 70m, Now.AddDays(2), Now.AddDays(3)), CancellationToken.None);

        _promotions.Inserted.Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_ProductNotOnSale_IsInserted()
    {
        _products.Add(new Product("MG-001", "name", "description", "image", price: 100m));

        await _handler.Handle(new CreatePromotionCommand("MG-001", 80m, Now, Now.AddDays(1)), CancellationToken.None);

        _promotions.Inserted.Should().ContainSingle();
    }

    [Theory]
    [InlineData(100)]
    [InlineData(120)]
    public async Task Handle_PriceNotBelowTheRegularPrice_ThrowsAndInsertsNothing(decimal promotionalPrice)
    {
        // On sale at 80: the price to beat is the regular 100, because this sale ends before the next one starts.
        _products.Add(new Product("MG-001", "name", "description", "image", price: 80m, wasPrice: 100m));

        var act = () => _handler.Handle(new CreatePromotionCommand("MG-001", promotionalPrice, Now.AddDays(2), Now.AddDays(3)), CancellationToken.None);

        await act.Should().ThrowAsync<PromotionalPriceTooHighException>();
        _promotions.Inserted.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_UnknownProduct_ThrowsProductNotFound()
    {
        var act = () => _handler.Handle(new CreatePromotionCommand("MG-404", 80m, Now, Now.AddDays(1)), CancellationToken.None);

        await act.Should().ThrowAsync<ProductNotFoundException>();
    }
}
