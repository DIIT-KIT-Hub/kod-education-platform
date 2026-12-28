using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Commands.CreateCaseFile;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.RollOverCaseFiles;

/// <summary>
/// Copies the open cases the user keeps.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RollOverCaseFilesHandler(OrganizationDbContext db, CaseFileDesk desk, IAuditLogger audit)
    : IRequestHandler<RollOverCaseFilesCommand, Result<RollOverResultDto>>
{
    /// <inheritdoc />
    public async Task<Result<RollOverResultDto>> HandleAsync(RollOverCaseFilesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var next = request.FromYear + 1;
        var scope = await desk.GetKeepScopeAsync(cancellationToken);
        var open = await CaseFileDesk.Within(db.CaseFiles.AsNoTracking(), scope)
            .Where(c => c.Year == request.FromYear && c.State == CaseFileState.Open)
            .Include(static c => c.OrganizationUnit)
            .OrderBy(static c => c.Index)
            .ToListAsync(cancellationToken);
        if (open.Count == 0)
        {
            return Error.Validation(Texts.T("У номенклатурі {0} року немає відкритих справ, які можна скопіювати.", request.FromYear));
        }

        return await DomainErrors.RunGuardedAsync<RollOverResultDto>(() => ModelRules.InTransactionAsync<Result<RollOverResultDto>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await desk.LockYearAsync(next, ct);
                var taken = await db.CaseFiles.AsNoTracking().Where(c => c.Year == next).Select(static c => c.Index).ToListAsync(ct);
                var known = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
                var copied = open.Where(c => c.OrganizationUnit!.IsActive && !known.Contains(c.Index)).ToList();
                if (known.Count + copied.Count > CaseFile.MaxPerYear)
                {
                    return Error.Validation(Texts.T("У номенклатурі одного року може бути щонайбільше {0} справ.", CaseFile.MaxPerYear), CreateCaseFileHandler.LimitCode);
                }

                db.CaseFiles.AddRange(copied.Select(c => c.CopyTo(next)));
                audit.Add(AuditActions.CaseFilesRolledOver, nameof(CaseFile), details: string.Create(CultureInfo.InvariantCulture, $"{request.FromYear} → {next}: скопійовано справ {copied.Count}"));
                var saved = await desk.SaveAsync(ct);
                return saved.IsSuccess ? new RollOverResultDto(next, copied.Count, open.Count - copied.Count) : saved.Error;
            },
            cancellationToken));
    }
}
