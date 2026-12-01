using ProductDetails.Infrastructure.Data.Products;

namespace ProductDetails.DbMigration.Migrations;

public class _001_initialize_productdetails : IMigration
{
    public async Task UpgradeAsync()
    {
        await DB.Default.CreateCollectionAsync<ProductEntity>(options => { });

        await DB.Default.Index<ProductEntity>()
            .Key(p => p.Stockcode, KeyType.Ascending)
            .Option(o => o.Unique = true)
            .CreateAsync();
    }
}
