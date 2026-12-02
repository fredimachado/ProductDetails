using FluentValidation.TestHelper;
using ProductDetails.Api.Products.Tags;

namespace ProductDetails.Api.Tests.Products;

public class TagRequestValidatorTests
{
    private readonly Validator _validator = new();

    [Theory]
    [InlineData("New")]
    [InlineData("BestSeller")]
    [InlineData("Clearance")]
    public void Validate_ManualCategory_AcceptsRequest(string category)
    {
        _validator.TestValidate(new Request("MG-001", category)).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("Save")]
    [InlineData("FlashDeal")]
    [InlineData("bestseller")]
    [InlineData("2")]
    [InlineData("")]
    public void Validate_InvalidCategory_ReturnsAllowedCategories(string category)
    {
        _validator.TestValidate(new Request("MG-001", category))
            .ShouldHaveValidationErrorFor(request => request.Category)
            .WithErrorMessage("Category must be one of New, BestSeller, Clearance.");
    }

    [Fact]
    public void Validate_EmptyStockcode_RejectsRequest()
    {
        _validator.TestValidate(new Request("", "New"))
            .ShouldHaveValidationErrorFor(request => request.Stockcode);
    }
}
