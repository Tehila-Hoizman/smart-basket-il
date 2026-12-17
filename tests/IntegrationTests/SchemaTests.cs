using Microsoft.EntityFrameworkCore;

namespace SmartBasket.IntegrationTests;

public sealed class SchemaTests(TestDatabase database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_migrations_are_applied()
    {
        await using var db = database.CreateDbContext();

        var pending = await db.Database.GetPendingMigrationsAsync(Ct);

        Assert.Empty(pending);
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("pg_trgm")]
    public async Task Required_extension_is_installed(string extension)
    {
        await using var db = database.CreateDbContext();
        await db.Database.OpenConnectionAsync(Ct);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT count(*) FROM pg_extension WHERE extname = @name";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "name";
        parameter.Value = extension;
        command.Parameters.Add(parameter);

        var count = Convert.ToInt32(await command.ExecuteScalarAsync(Ct));

        Assert.Equal(1, count);
    }
}
