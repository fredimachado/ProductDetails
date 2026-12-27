using FluentAssertions;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;
using ProductDetails.Domain.Tags;
using ProductDetails.Domain.Tags.Commands;
using ProductDetails.Domain.Tests.Promotions;

namespace ProductDetails.Domain.Tests.Tags;

public class ProductTagCommandHandlerTests
{
    private const string Stockcode = "MG-001";
    private const string UnknownStockcode = "ZZ-999";

    private readonly FakeTagRepository _tags = new();
    private readonly AssignProductTagCommandHandler _assign;
    private readonly RemoveProductTagCommandHandler _remove;

    public ProductTagCommandHandlerTests()
    {
        var products = new FakeProductRepository();
        products.Add(new Product(Stockcode, "name", "description", "image", price: 100m));
        _assign = new AssignProductTagCommandHandler(products, _tags);
        _remove = new RemoveProductTagCommandHandler(products, _tags);
    }

    [Fact]
    public async Task Assign_AddsEnabledInformationTag()
    {
        await _assign.Handle(new(Stockcode, TagCategory.BestSeller), CancellationToken.None);

        Assert.NotNull(_tags.Saved);
        _tags.Saved.Stockcode.Should().Be(Stockcode);
        _tags.Saved.Tags.Should().ContainSingle().Which
            .Should().Be(new Tag(TagKind.Information, TagCategory.BestSeller, ""));
        _tags.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task Assign_WhenAlreadyAssigned_KeepsOneTag()
    {
        _tags.Add(new ProductTag(Stockcode, [new(TagKind.Information, TagCategory.BestSeller, "")]));

        await _assign.Handle(new(Stockcode, TagCategory.BestSeller), CancellationToken.None);

        var productTag = await _tags.GetByStockcodeAsync(Stockcode, CancellationToken.None);
        Assert.NotNull(productTag);
        productTag.Tags.Should().ContainSingle().Which.Category.Should().Be(TagCategory.BestSeller);
    }

    [Theory]
    [InlineData(Stockcode)]
    [InlineData(UnknownStockcode)]
    public async Task Assign_PromotionCategory_ThrowsAndSavesNothing(string stockcode)
    {
        var act = () => _assign.Handle(new(stockcode, TagCategory.Save), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTagCategoryException>()
            .WithMessage("Tag Save cannot be changed by an admin. Allowed: New, BestSeller, Clearance.");
        _tags.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task Assign_UnknownProduct_ThrowsProductNotFound()
    {
        var act = () => _assign.Handle(new(UnknownStockcode, TagCategory.New), CancellationToken.None);

        await act.Should().ThrowAsync<ProductNotFoundException>()
            .WithMessage("The product ZZ-999 was not found.");
        _tags.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AddPromotionTags_SamePromotionTwice_KeepsOneSaveTag()
    {
        var handler = new AddPromotionTagsCommandHandler(_tags);
        var command = new AddPromotionTagsCommand("promo-1", Stockcode, 100m, 80m, DateTimeOffset.UtcNow.AddDays(30));

        await handler.Handle(command, CancellationToken.None);
        await handler.Handle(command, CancellationToken.None);

        var productTag = await _tags.GetByStockcodeAsync(Stockcode, CancellationToken.None);
        Assert.NotNull(productTag);
        productTag.Tags.Should().ContainSingle().Which.Value.Should().Be(20m);
    }

    [Fact]
    public async Task Remove_DisablesOnlyThatCategory()
    {
        _tags.Add(new ProductTag(Stockcode,
        [
            new(TagKind.Information, TagCategory.BestSeller, ""),
            new(TagKind.Information, TagCategory.New, ""),
            new(TagKind.Promotion, TagCategory.Save, "promo-1", 3m)
        ]));

        await _remove.Handle(new(Stockcode, TagCategory.BestSeller), CancellationToken.None);

        Assert.NotNull(_tags.Saved);
        _tags.Saved.Tags.Should().BeEquivalentTo(new Tag[]
        {
            new(TagKind.Information, TagCategory.BestSeller, "") { IsEnabled = false },
            new(TagKind.Information, TagCategory.New, ""),
            new(TagKind.Promotion, TagCategory.Save, "promo-1", 3m)
        });
    }

    [Theory]
    [InlineData(Stockcode)]
    [InlineData(UnknownStockcode)]
    public async Task Remove_PromotionCategory_Throws(string stockcode)
    {
        var saveTag = new Tag(TagKind.Promotion, TagCategory.Save, "promo-1", 3m);
        _tags.Add(new ProductTag(Stockcode, [saveTag]));

        var act = () => _remove.Handle(new(stockcode, TagCategory.Save), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTagCategoryException>();
        _tags.SaveCount.Should().Be(0);
        var productTag = await _tags.GetByStockcodeAsync(Stockcode, CancellationToken.None);
        Assert.NotNull(productTag);
        productTag.Tags.Should().ContainSingle().Which.Should().Be(saveTag);
    }

    [Fact]
    public async Task Remove_WhenNotAssigned_ChangesNothing()
    {
        var newTag = new Tag(TagKind.Information, TagCategory.New, "");
        _tags.Add(new ProductTag(Stockcode, [newTag]));

        await _remove.Handle(new(Stockcode, TagCategory.Clearance), CancellationToken.None);

        var productTag = await _tags.GetByStockcodeAsync(Stockcode, CancellationToken.None);
        Assert.NotNull(productTag);
        productTag.Tags.Should().ContainSingle().Which.Should()
            .Be(new Tag(TagKind.Information, TagCategory.New, ""));
    }

    [Fact]
    public async Task Remove_WhenProductHasNoTagRecord_SavesNothing()
    {
        await _remove.Handle(new(Stockcode, TagCategory.Clearance), CancellationToken.None);

        _tags.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task Assign_AfterRemoval_RestoresTheTag()
    {
        _tags.Add(new ProductTag(Stockcode, [new(TagKind.Information, TagCategory.BestSeller, "")]));

        await _remove.Handle(new(Stockcode, TagCategory.BestSeller), CancellationToken.None);
        var afterRemoval = await _tags.GetByStockcodeAsync(Stockcode, CancellationToken.None);
        Assert.NotNull(afterRemoval);
        afterRemoval.Tags.Should().BeEmpty();

        await _assign.Handle(new(Stockcode, TagCategory.BestSeller), CancellationToken.None);

        var afterAssignment = await _tags.GetByStockcodeAsync(Stockcode, CancellationToken.None);
        Assert.NotNull(afterAssignment);
        afterAssignment.Tags.Should().ContainSingle().Which
            .Should().Be(new Tag(TagKind.Information, TagCategory.BestSeller, ""));
    }
}
