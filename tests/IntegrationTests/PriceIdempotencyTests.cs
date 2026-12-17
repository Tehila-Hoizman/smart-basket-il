using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartBasket.Core.Entities;

namespace SmartBasket.IntegrationTests;

/// <summary>
/// prices has a unique index on (chain_item_id, store_id, valid_from). valid_from is the file's
/// published_at, so a file that is ingested twice (a retry) cannot create duplicate price rows.
/// </summary>
public sealed class PriceIdempotencyTests(TestDatabase database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset PublishedAt = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Same_item_store_and_valid_from_is_rejected_but_a_later_valid_from_is_accepted()
    {
        await using var db = database.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct); // rolled back on dispose
        var (item, store) = await AddItemAndStoreAsync(db);

        db.Prices.Add(NewPrice(item, store, 9.90m, PublishedAt));
        await db.SaveChangesAsync(Ct);

        // A later file with a changed price: a new row is fine.
        db.Prices.Add(NewPrice(item, store, 10.90m, PublishedAt.AddHours(1)));
        await db.SaveChangesAsync(Ct);

        // The first file again (a retry): rejected by the database.
        db.Prices.Add(NewPrice(item, store, 9.90m, PublishedAt));
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("ix_prices_chain_item_id_store_id_valid_from", postgres.ConstraintName);
    }

    private static async Task<(ChainItem Item, Store Store)> AddItemAndStoreAsync(
        Infrastructure.Persistence.SmartBasketDbContext db)
    {
        var chain = new Chain { ChainCode = "7290000000001", Name = "Test chain" };
        db.Chains.Add(chain);
        await db.SaveChangesAsync(Ct);

        var store = new Store { ChainId = chain.Id, StoreCode = 1, Name = "Test store" };
        var item = new ChainItem { ChainId = chain.Id, ItemCode = "7290000000017", RawName = "Test item" };
        db.AddRange(store, item);
        await db.SaveChangesAsync(Ct);

        return (item, store);
    }

    private static PriceRecord NewPrice(ChainItem item, Store store, decimal price, DateTimeOffset validFrom) =>
        new()
        {
            ChainItemId = item.Id,
            StoreId = store.Id,
            Price = price,
            ValidFrom = validFrom,
            SourceFile = $"PriceFull7290000000001-001-001-{validFrom:yyyyMMdd-HHmmss}.gz",
        };
}
