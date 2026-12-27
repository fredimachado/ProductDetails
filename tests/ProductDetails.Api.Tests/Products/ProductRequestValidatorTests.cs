using FluentValidation.TestHelper;
using Insert = ProductDetails.Api.Products.Insert;
using Update = ProductDetails.Api.Products.Update;

namespace ProductDetails.Api.Tests.Products;

public class ProductRequestValidatorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Validate_MissingImage_RejectsRequest(string? image)
    {
        // The GraphQL schema promises an image, so one product without it would fail the whole list.
        new Insert.Validator().TestValidate(new Insert.Request("MG-001", "Name", "Description", image!, 10m))
            .ShouldHaveValidationErrorFor(request => request.Image);
        new Update.Validator().TestValidate(new Update.Request("MG-001", "Name", "Description", image!, 10m))
            .ShouldHaveValidationErrorFor(request => request.Image);
    }
}
