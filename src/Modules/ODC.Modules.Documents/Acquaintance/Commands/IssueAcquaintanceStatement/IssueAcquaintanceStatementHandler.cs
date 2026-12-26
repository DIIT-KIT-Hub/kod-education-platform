using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.IssueAcquaintanceStatement;

/// <summary>
/// Checks that the person may acknowledge the document by a signature and writes the statement; nothing is stored. Like a
/// signature of a document it needs a taxpayer number the person confirmed, told before any key is read.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="recorder">Whether the person is asked.</param>
/// <param name="taxNumbers">The taxpayer numbers of the accounts.</param>
/// <param name="statements">Writes the statements.</param>
internal sealed class IssueAcquaintanceStatementHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    AcquaintanceRecorder recorder,
    SignerTaxNumbers taxNumbers,
    AcquaintanceStatements statements) : IRequestHandler<IssueAcquaintanceStatementCommand, Result<AcquaintanceStatementDto>>
{
    /// <inheritdoc />
    public async Task<Result<AcquaintanceStatementDto>> HandleAsync(IssueAcquaintanceStatementCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!await recorder.IsAskedAsync(request.DocumentId, request.RoundId, me, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var round = await db.AcquaintanceRounds.AsNoTracking().FirstAsync(r => r.Id == request.RoundId, cancellationToken);
        var entry = await db.AcquaintanceEntries.AsNoTracking().Include(static e => e.Member).FirstAsync(e => e.RoundId == request.RoundId && e.MemberId == me, cancellationToken);
        if (round.State != AcquaintanceRoundState.Open)
        {
            return AcquaintanceDesk.Closed();
        }

        if (entry.State == AcquaintanceEntryState.Acknowledged)
        {
            return Error.Conflict(Texts.T("Ви вже ознайомилися з цим документом."));
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstAsync(d => d.Id == request.DocumentId, cancellationToken);
        if (!document.IsFile(request.FileSha256))
        {
            return AcquaintanceRecorder.DocumentChanged();
        }

        var number = await taxNumbers.RequireConfirmedAsync(me, cancellationToken);
        if (!number.IsSuccess)
        {
            return number.Error;
        }

        var annexes = await db.Documents.AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(d => d.PackageId == request.DocumentId)
            .OrderBy(static d => d.PackageOrder)
            .ToListAsync(cancellationToken);
        var (token, statement) = statements.Issue(entry, round, document, annexes);
        return new AcquaintanceStatementDto(token, Convert.ToBase64String(statement.Text), statement.IssuedAt + AcquaintanceStatements.Lifetime);
    }
}
