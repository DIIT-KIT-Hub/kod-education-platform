using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.FileDocument;

/// <summary>
/// Files the whole package. Both cases count their documents, so two people filing into one case at once race for it: the
/// loser reads everything again.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="holds">The legal holds.</param>
/// <param name="documents">The shared document rules.</param>
/// <param name="packages">Records what happened to every document.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class FileDocumentHandler(
    OrganizationDbContext db,
    CaseFileDesk desk,
    LegalHolds holds,
    DocumentService documents,
    DocumentPackages packages,
    ICurrentUser currentUser,
    TimeProvider time) : IRequestHandler<FileDocumentCommand, Result>
{
    /// <summary>
    /// How many times a lost race is run again: several people often file into one case.
    /// </summary>
    private const int MaxAttempts = 5;

    /// <inheritdoc />
    public async Task<Result> HandleAsync(FileDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await FileAsync(request, me, cancellationToken);
                }
                catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
                {
                    db.DiscardChanges();
                }
            }
        });
    }

    /// <summary>
    /// Files the package once.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="me">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    private async Task<Result> FileAsync(FileDocumentCommand request, Guid me, CancellationToken cancellationToken)
    {
        var found = await documents.FindPackageAsync(db.Documents, request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        var scope = await desk.GetKeepScopeAsync(cancellationToken);
        if (!package.Documents.All(d => scope.Contains(d.OrganizationUnitId)))
        {
            return Error.Forbidden();
        }

        var target = await desk.FindKeptAsync(request.CaseFileId, cancellationToken);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        var caseFile = target.Value;
        if (package.Documents.All(d => d.CaseFileId == caseFile.Id))
        {
            return Result.Success();
        }

        if (await LeaveAsync(package, caseFile.Id, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var now = time.GetUtcNow();
        var moved = package.Documents.Where(d => d.CaseFileId != caseFile.Id).ToList();
        caseFile.Take(moved.Count);
        foreach (var document in moved)
        {
            document.FileInto(caseFile.Id, me, now);
            packages.Record(AuditActions.CaseFileDocumentFiled, package, document, $"{document.RegistrationNumber}: {caseFile.Name}");
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// Takes the package out of the case it lies in: an open one the user keeps, which no legal hold covers.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="targetId">The case it goes to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> LeaveAsync(DocumentPackage package, Guid targetId, CancellationToken cancellationToken)
    {
        foreach (var filed in package.Documents.Where(d => d.CaseFileId is not null && d.CaseFileId != targetId).GroupBy(static d => d.CaseFileId!.Value).ToList())
        {
            var source = await desk.FindKeptAsync(filed.Key, cancellationToken);
            if (!source.IsSuccess)
            {
                return Error.Forbidden();
            }

            if (await holds.HeldCases().ContainsAsync(filed.Key, cancellationToken))
            {
                return Error.Conflict(Texts.T("Документ лежить у справі, яку заборонено знищувати, тому перемістити його не можна."), LegalHolds.HeldCode);
            }

            source.Value.Release(filed.Count());
        }

        return null;
    }
}
