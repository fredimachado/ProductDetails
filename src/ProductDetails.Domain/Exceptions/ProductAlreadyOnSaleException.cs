namespace ProductDetails.Domain.Exceptions;

public sealed class ProductAlreadyOnSaleException(string stockcode, decimal price, decimal wasPrice)
    : DomainException($"Product {stockcode} is already on sale at {price} (regular price {wasPrice}). Schedule the new promotion after the current sale ends.")
{
    public string Stockcode { get; } = stockcode;
    public decimal Price { get; } = price;
    public decimal WasPrice { get; } = wasPrice;
}
