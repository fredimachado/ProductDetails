namespace ProductDetails.Domain.Exceptions;

public sealed class DuplicateProductException(string stockcode)
    : DomainException($"Product {stockcode} already exists.")
{
    public string Stockcode { get; } = stockcode;
}
