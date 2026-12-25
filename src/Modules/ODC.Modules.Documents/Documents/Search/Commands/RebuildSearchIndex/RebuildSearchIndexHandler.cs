using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Search.Commands.RebuildSearchIndex;

/// <summary>
/// Marks the texts as read by an earlier version of the extraction, in the transaction of the audit entry, and wakes the
/// indexing.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="managed">The documents the user manages.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="queue">Wakes the indexing.</param>
/// <param name="organization">The organization of the request.</param>
internal sealed class RebuildSearchIndexHandler(
    OrganizationDbContext db,
    ManagedTexts managed,
    IAuditLogger audit,
    DocumentIndexQueue queue,
    OrganizationContext organization) : IRequestHandler<RebuildSearchIndexCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RebuildSearchIndexCommand request, CancellationToken cancellationToken)
    {
        var documents = (await managed.FindDocumentsAsync(cancellationToken)).Select(static d => d.Id);
        _ = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // The strategy may run this again after a lost connection: the entry is the attempt's own.
                db.DiscardChanges();
                audit.Discard();
                var marked = await db.DocumentTexts
                    .Where(t => documents.Contains(t.DocumentId))
                    .ExecuteUpdateAsync(
                        static set => set
                            .SetProperty(static t => t.ExtractorVersion, DocumentText.StaleVersion)
                            .SetProperty(static t => t.Attempts, 0)
                            .SetProperty(static t => t.NextAttemptAt, (DateTimeOffset?)null),
                        ct);
                audit.Add(AuditActions.DocumentsReindexRequested);
                _ = await db.SaveChangesAsync(ct);
                return marked;
            },
            cancellationToken);
        if (organization.Current is { } current)
        {
            queue.Request(current.Id);
        }

        return Result.Success();
    }
}
