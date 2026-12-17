using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartBasket.Core.Entities;

namespace SmartBasket.IntegrationTests;

/// <summary>
/// The pgvector mapping on EF Core 11: Pgvector.EntityFrameworkCore 0.3.0 was built for EF Core 9,
/// so these tests are the proof that it works (ADR 0004).
/// </summary>
public sealed class ProductEmbeddingTests(TestDatabase database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Embedding_and_hebrew_name_round_trip_through_the_database()
    {
        await using var db = database.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct); // rolled back on dispose

        var embedding = Enumerable.Range(0, Product.EmbeddingColumnDimensions)
            .Select(i => MathF.Sin(i) / 3f)
            .ToArray();
        var product = new Product
        {
            CanonicalName = "חלב 3% 1 ליטר",
            Embedding = embedding,
            EmbeddingModel = "test-model",
            EmbeddingDimensions = Product.EmbeddingColumnDimensions,
        };
        db.Products.Add(product);
        await db.SaveChangesAsync(Ct);

        // Forget the tracked instance, so the values below really come from PostgreSQL.
        db.ChangeTracker.Clear();
        var loaded = await db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id, Ct);

        Assert.Equal(embedding, loaded.Embedding); // vector stores float4: exact for float values
        Assert.Equal("חלב 3% 1 ליטר", loaded.CanonicalName);
    }

    [Fact]
    public async Task Embedding_without_model_is_rejected_by_check_constraint()
    {
        await using var db = database.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);

        db.Products.Add(new Product
        {
            CanonicalName = "Embedding without metadata",
            Embedding = new float[Product.EmbeddingColumnDimensions],
        });

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgres.SqlState);
        Assert.Equal("ck_products_embedding_metadata", postgres.ConstraintName);
    }
}
