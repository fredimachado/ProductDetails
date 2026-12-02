namespace ProductDetails.Domain.Exceptions;

public sealed class ProductNotOnSaleException(string stockcode)
    : DomainException($"Product {stockcode} is not on sale, so there is no promotion to stop.")
{
    public string Stockcode { get; } = stockcode;
}
