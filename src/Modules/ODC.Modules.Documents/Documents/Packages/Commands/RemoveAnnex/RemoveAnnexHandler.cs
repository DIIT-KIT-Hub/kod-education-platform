using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.RemoveAnnex;

/// <summary>
/// Deletes the annex and, after the save, its files; one that keeps signatures, annulled ones too, leaves the package as a
/// document of its own, which its author may archive. The annexes after it move up; numbers stay.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="annexes">The rules of annexes.</param>
/// <param name="packages">Records the removal.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="domainEvents">Tells that the document is gone.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RemoveAnnexHandler(
    OrganizationDbContext db,
    DocumentAnnexes annexes,
    DocumentPackages packages,
    IFileStorage fileStorage,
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

        var deleted = annex.CanBeDeleted;
        List<string> stored = [annex.File.StorageKey];
        if (annex.SentVersion is { } sent && !stored.Contains(sent.File.StorageKey, StringComparer.Ordinal))
        {
            stored.Add(sent.File.StorageKey);
        }

        var result = await DomainErrors.RunGuardedAsync(async () =>
        {
            packages.Record(AuditActions.DocumentAnnexRemoved, package, annex, $"{annex.RegistrationNumber} «{annex.Title}»");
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
            foreach (var storageKey in stored)
            {
                await fileStorage.DeleteAsync(storageKey, CancellationToken.None);
            }
        }

        return result;
    }
}
