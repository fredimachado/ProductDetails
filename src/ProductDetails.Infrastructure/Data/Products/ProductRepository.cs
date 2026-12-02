using MongoDB.Entities;
using MongoDB.Driver;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Products;

namespace ProductDetails.Infrastructure.Data.Products;

internal class ProductRepository : IProductRepository
{
    // Resolved per call: DB.Default is initialized by MongoDbInitializer when the host starts, which is after
    // endpoints/handlers may have been constructed.
    private static DB Db => DB.Default;

    public async Task<IEnumerable<Product>> GetAllAsync(CancellationToken cancellationToken)
    {
        return await Db.Find<ProductEntity, Product>()
            .Project(p => new(p.Stockcode, p.Name, p.Description, p.Image, p.Price, p.WasPrice, p.PromotionId))
            .ExecuteAsync(cancellationToken);
    }

    public async Task<IEnumerable<Product>> GetByStockcodeAsync(string[] stockcodes, CancellationToken cancellationToken)
    {
        return await Db.Find<ProductEntity, Product>()
            .Match(p => stockcodes.Contains(p.Stockcode))
            .Project(p => new(p.Stockcode, p.Name, p.Description, p.Image, p.Price, p.WasPrice, p.PromotionId))
            .ExecuteAsync(cancellationToken);
    }

    public async Task<Product?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken)
    {
        return await Db.Find<ProductEntity, Product>()
            .Match(p => p.Stockcode == stockcode)
            .Project(p => new(p.Stockcode, p.Name, p.Description, p.Image, p.Price, p.WasPrice, p.PromotionId))
            .ExecuteFirstAsync(cancellationToken);
    }

    public async Task InsertAsync(Product product, CancellationToken cancellationToken)
    {
        var entity = new ProductEntity(product.Stockcode, product.Name, product.Description, product.Image, product.Price, product.WasPrice, product.PromotionId);

        try
        {
            await Db.InsertAsync(entity, cancellation: cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new DuplicateProductException(product.Stockcode);
        }
    }

    public async Task UpdateAsync(Product product, CancellationToken cancellationToken)
    {
        var entity = new ProductEntity(product.Stockcode, product.Name, product.Description, product.Image, product.Price, product.WasPrice, product.PromotionId);

        await Db.Update<ProductEntity>()
            .Match(p => p.Stockcode == product.Stockcode)
            .ModifyWith(entity)
            .ExecuteAsync(cancellationToken);
    }
}
