namespace ProductDetails.Domain.Exceptions;

public sealed class PromotionalPriceTooHighException(string stockcode, decimal promotionalPrice, decimal regularPrice)
    : DomainException($"The promotional price {promotionalPrice} of product {stockcode} must be lower than its regular price {regularPrice}.");
