using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.UnitTests.DocumentTypes;

/// <summary>
/// What an emptied test database holds: the built-in types exactly as the model seeds them, whatever the class before changed.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class BuiltInTypesResetTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_next_class_gets_the_built_in_types_as_the_model_seeds_them_r16_05()
    {
        // Review R16-05: a test made every type a contract, and the classes after it failed on those databases.
        database.Reset();
        await using (var db = new OrganizationDbContext(database.OrganizationOptions))
        {
            _ = await db.Set<DocumentType>().ExecuteUpdateAsync(static s => s.SetProperty(static t => t.IsContract, true), Token);
        }

        database.Reset();

        await using var after = new OrganizationDbContext(database.OrganizationOptions);
        Assert.Equal([BuiltInDocumentTypes.Contract], await after.Set<DocumentType>().Where(static t => t.IsContract).Select(static t => t.Id).ToListAsync(Token));
    }
}
