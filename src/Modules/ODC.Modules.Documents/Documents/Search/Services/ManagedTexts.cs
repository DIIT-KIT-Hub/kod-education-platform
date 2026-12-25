using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The documents whose index the current user looks after (scoped): those they see in the units where a position of theirs
/// grants <c>documents.manage</c>, annexes among them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="accessScope">Where the user manages documents.</param>
internal sealed class ManagedTexts(OrganizationDbContext db, DocumentVisibility visibility, IAccessScope accessScope)
{
    /// <summary>
    /// Finds the documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query.</returns>
    public async Task<IQueryable<Document>> FindDocumentsAsync(CancellationToken cancellationToken)
    {
        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken);
        if (scope.Units is not { } managed)
        {
            return documents;
        }

        var units = managed.ToList();
        return documents.Where(d => units.Contains(d.OrganizationUnitId));
    }
}
