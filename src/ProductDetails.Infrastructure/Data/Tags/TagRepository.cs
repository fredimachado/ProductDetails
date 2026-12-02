using MongoDB.Entities;
using ProductDetails.Domain.Tags;
using System.Linq.Expressions;

namespace ProductDetails.Infrastructure.Data.Tags;

internal class TagRepository : ITagRepository
{
    // Resolved per call: DB.Default is initialized by MongoDbInitializer when the host starts, which is after
    // endpoints/handlers may have been constructed.
    private static DB Db => DB.Default;

    public async Task<ProductTag?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken)
    {
        return await Db.Find<ProductTagEntity, ProductTag>()
            .Match(t => t.Stockcode == stockcode)
            .Project(EnabledTagsProjection)
            .ExecuteFirstAsync(cancellationToken);
    }

    public async Task<IEnumerable<ProductTag>> GetByStockcodeAsync(string[] stockcodes, CancellationToken cancellationToken)
    {
        return await Db.Find<ProductTagEntity, ProductTag>()
            .Match(t => stockcodes.Contains(t.Stockcode))
            .Project(EnabledTagsProjection)
            .ExecuteAsync(cancellationToken);
    }

    public async Task SaveAsync(ProductTag productTag, CancellationToken cancellationToken)
    {
        var existingProductTag = await Db.Find<ProductTagEntity>()
            .Match(t => t.Stockcode == productTag.Stockcode)
            .ExecuteFirstAsync(cancellationToken);

        if (existingProductTag == null)
        {
            await Db.InsertAsync(new ProductTagEntity(productTag.Stockcode, productTag.Tags.Select(t => new Tag(t.Kind, t.Category, t.PromotionId, t.IsEnabled, t.Value)).ToArray()), cancellation: cancellationToken);
        }
        else
        {
            existingProductTag.CombineTags(productTag.Tags);

            await Db.Update<ProductTagEntity>()
                .Match(t => t.Stockcode == productTag.Stockcode)
                .ModifyWith(existingProductTag)
                .ExecuteAsync(cancellationToken);
        }
    }

    private readonly static Expression<Func<ProductTagEntity, ProductTag>> EnabledTagsProjection =
        p => new(p.Stockcode, p.Tags
                .Where(t => t.IsEnabled)
                .Select(t => new Domain.Tags.Tag(t.Kind, t.Category, t.PromotionId, t.Value)).ToArray());
}
