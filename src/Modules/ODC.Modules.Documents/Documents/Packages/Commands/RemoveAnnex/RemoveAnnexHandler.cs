using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.RemoveAnnex;

/// <summary>
/// Deletes the annex and, after the save, its files; one that keeps signatures, annulled ones too, leaves the package as a
/// document of its own, which its author may archive. The annexes after it move up; numbers stay.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="annexes">The rules of annexes.</param>
/// <param name="packages">Records the removal.</param>
/// <param name="files">The stored files of documents.</param>
/// <param name="domainEvents">Tells that the document is gone.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RemoveAnnexHandler(
    OrganizationDbContext db,
    DocumentAnnexes annexes,
    DocumentPackages packages,
    DocumentFiles files,
    DomainEvents domainEvents,
    TimeProvider timeProvider) : IRequestHandler<RemoveAnnexCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveAnnexCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await annexes.FindToChangeAsync(request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        if (package.Annexes.FirstOrDefault(a => a.Id == request.AnnexId) is not { } annex)
        {
            return DocumentAnnexes.NotFound();
        }

        if (await annexes.CheckReceivedAsync(package.Main, annex, cancellationToken) is { } received)
        {
            return received;
        }

        var deleted = annex.CanBeDeleted;
        List<string> stored = [annex.File.StorageKey];
        if (annex.SentVersion is { } sent && !stored.Contains(sent.File.StorageKey, StringComparer.Ordinal))
        {
            stored.Add(sent.File.StorageKey);
        }

        var result = await DomainErrors.RunGuardedAsync(async () =>
        {
            // Of a registered incoming document the trail says what was taken off, since the file goes with the annex.
            var late = package.Main.KeepsReceivedFiles ? $"; додано після реєстрації, SHA-256 {annex.File.Sha256}" : string.Empty;
            packages.Record(AuditActions.DocumentAnnexRemoved, package, annex, $"{annex.NumberInTrail} «{annex.Title}»{late}");
            var order = 0;
            foreach (var other in package.Annexes.Where(a => a.Id != annex.Id))
            {
                other.MoveTo(++order);
            }

            package.Main.CountAnnexes(order);
            package.Main.Touch(timeProvider.GetUtcNow());
            if (deleted)
            {
                db.Documents.Remove(annex);
                domainEvents.Raise(new ItemDeleted(annex.Id));
            }
            else
            {
                annex.Leave();
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });

        if (result.IsSuccess && deleted)
        {
            await files.DeleteUnnamedAsync(stored);
        }

        return result;
    }
}
