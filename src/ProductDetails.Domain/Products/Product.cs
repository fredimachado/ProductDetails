using ProductDetails.Domain.Exceptions;

namespace ProductDetails.Domain.Products;

public record Product(string Stockcode, string Name, string Description, string Image)
{
    public Product(string stockcode, string name, string description, string image, decimal price, decimal? wasPrice = null)
        : this(stockcode, name, description, image)
    {
        Price = price;
        WasPrice = wasPrice;
    }

    public decimal Price { get; private set; }
    public decimal? WasPrice { get; private set; }

    public Product Revise(string name, string description, string image, decimal regularPrice)
    {
        if (WasPrice is null)
        {
            return new Product(Stockcode, name, description, image, regularPrice);
        }

        if (regularPrice <= Price)
        {
            throw new InvalidRegularPriceException(Stockcode, regularPrice, Price);
        }

        return new Product(Stockcode, name, description, image, Price, regularPrice);
    }

    internal void DisablePromotionalPrice()
    {
        if (WasPrice is null || WasPrice.Value <= 0)
        {
            throw new InvalidWasPriceException(Stockcode, WasPrice);
        }

        Price = WasPrice.Value;
        WasPrice = null;
    }

    internal void SetPromotionalPrice(decimal promotionalPrice, string promotionId)
    {
        // Applying a second sale would overwrite WasPrice with the sale price and lose the regular price.
        if (WasPrice is { } wasPrice)
        {
            throw new ProductAlreadyOnSaleException(Stockcode, Price, wasPrice);
        }

        if (promotionalPrice >= Price)
        {
            throw new InvalidPromotionException(promotionId, Price, promotionalPrice);
        }

        WasPrice = Price;
        Price = promotionalPrice;
    }
}
