using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Web.Infrastructure.Persistence;
using ODC.Web.Modules.Documents.Persistence;

namespace ODC.Web.Modules.Documents;

/// <summary>
/// Issues registration numbers from a PostgreSQL sequence: <c>{year}/{number:000000}</c>.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentNumberGenerator(OrganizationDbContext db, TimeProvider timeProvider) : IDocumentNumberGenerator
{
    /// <inheritdoc />
    public async Task<string> NextAsync(CancellationToken cancellationToken)
    {
        var next = await db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{DocumentConfiguration.NumberSequence}') AS \"Value\"")
            .SingleAsync(cancellationToken);

        return string.Create(CultureInfo.InvariantCulture, $"{timeProvider.GetUtcNow().Year}/{next:D6}");
    }
}
