using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SmartBasket.Infrastructure;

namespace SmartBasket.IntegrationTests;

public sealed class HealthEndpointTests(TestDatabase database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Health_returns_200_when_the_database_is_reachable()
    {
        // "Testing", not "Development": the Api's own User Secrets (which point at the dev
        // database) load only in Development. The test connection string is the only one.
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host => host
                .UseEnvironment("Testing")
                .UseSetting($"ConnectionStrings:{DependencyInjection.ConnectionStringName}", database.ConnectionString));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(Ct));
    }
}
