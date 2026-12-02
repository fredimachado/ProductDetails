using ProductDetails.Domain.Exceptions;

namespace ProductDetails.Domain.Products;

public record Product(string Stockcode, string Name, string Description, string Image)
{
    public Product(string stockcode, string name, string description, string image, decimal price, decimal? wasPrice = null, string? promotionId = null)
        : this(stockcode, name, description, image)
    {
        Price = price;
        WasPrice = wasPrice;
        PromotionId = promotionId;
    }

    public decimal Price { get; private set; }
    public decimal? WasPrice { get; private set; }
    public string? PromotionId { get; private set; }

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

        return new Product(Stockcode, name, description, image, Price, regularPrice, PromotionId);
    }

    /// <summary>Reverts the sale if <paramref name="promotionId"/> is the promotion that started it.</summary>
    /// <returns>False when another promotion's sale is running, which is left as it is.</returns>
    internal bool DisablePromotionalPrice(string promotionId)
    {
        // PromotionId is null for sales applied before products recorded it; those revert as before.
        if (PromotionId is not null && PromotionId != promotionId)
        {
            return false;
        }

        if (WasPrice is null || WasPrice.Value <= 0)
        {
            throw new InvalidWasPriceException(Stockcode, WasPrice);
        }

        Price = WasPrice.Value;
        WasPrice = null;
        PromotionId = null;
        return true;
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
        PromotionId = promotionId;
    }
}
