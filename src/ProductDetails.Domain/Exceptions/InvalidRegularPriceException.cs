namespace ProductDetails.Domain.Exceptions;

public sealed class InvalidRegularPriceException(string stockcode, decimal regularPrice, decimal salePrice)
    : DomainException($"The regular price {regularPrice} of product {stockcode} must be higher than its current sale price {salePrice}.");
