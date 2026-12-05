using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.IntegrationTests.Hosting;
using ODC.Platform.Infrastructure.Persistence;

namespace ODC.IntegrationTests.Production;

/// <summary>
/// The cabinet started in Production (<see cref="OdcApplication.InProduction"/>: databases of its own, the settings a
/// production start requires): it starts, sends HSTS for its public name, answers only for its own host, keeps the
/// OpenAPI document to Development, seeds no demo accounts and encrypts its Data Protection keys with the certificate.
/// </summary>
/// <param name="app">The shared host (it only keeps the test in the collection that owns the database server).</param>
[Collection(IntegrationCollection.Name)]
public sealed class ProductionTests(OdcApplication app)
{
    [Fact]
    public async Task A_production_start_serves_the_site_by_the_production_rules()
    {
        app.RequireServer();
        await using var production = await OdcApplication.InProduction();
        var token = TestContext.Current.CancellationToken;
        using var client = production.CreateApiClient();

        using (var context = await client.GetAsync("/api/v1/auth/context"))
        {
            Assert.Equal(HttpStatusCode.OK, context.StatusCode);
            Assert.Equal("max-age=31536000", Assert.Single(context.Headers.GetValues("Strict-Transport-Security")));
            Assert.True(context.Headers.Contains("Content-Security-Policy"));
            Assert.False(context.Headers.Contains("Server"));
        }

        // The API description is for Development only: in Production nothing maps it, and an address no endpoint serves
        // falls under the fallback policy (a signed-in user), as in Development it is open to everyone.
        using (var openApi = await client.GetAsync("/openapi/v1.json"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, openApi.StatusCode);
        }

        // Another host name is refused (AllowedHosts), so links and redirects are never built from a forged Host.
        using (var other = production.CreateDefaultClient(new Uri("https://odc.example.net")))
        using (var refused = await other.GetAsync(new Uri("/api/v1/auth/context", UriKind.Relative), token))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        // No demo accounts, only the first administrator (awaiting activation), and the keys encrypted at rest.
        var (accounts, keys) = await production.InScopeAsync(async services =>
        {
            var db = services.GetRequiredService<MasterDbContext>();
            return (await db.Users.Select(static u => u.Email).ToListAsync(token), await db.DataProtectionKeys.Select(static k => k.Xml).ToListAsync(token));
        });
        Assert.Equal(["admin@example.com"], accounts);
        Assert.NotEmpty(keys);
        Assert.All(keys, static xml =>
        {
            Assert.Contains("encryptedSecret", xml!, StringComparison.Ordinal);
            Assert.DoesNotContain("<value>", xml!, StringComparison.Ordinal);
        });
    }
}
