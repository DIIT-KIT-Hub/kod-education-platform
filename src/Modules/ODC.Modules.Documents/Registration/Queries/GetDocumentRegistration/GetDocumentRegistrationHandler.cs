using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.GetDocumentRegistration;

/// <summary>
/// Reads what the journal says and what the user may do about it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="documents">Who sees a document.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="desk">Whose documents the user registers.</param>
internal sealed class GetDocumentRegistrationHandler(OrganizationDbContext db, DocumentService documents, DocumentVisibility visibility, RegistrationDesk desk)
    : IRequestHandler<GetDocumentRegistrationQuery, Result<DocumentRegistrationStateDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentRegistrationStateDto>> HandleAsync(GetDocumentRegistrationQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await documents.IsVisibleAsync(request.DocumentId, cancellationToken)
            || await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == request.DocumentId, cancellationToken) is not { } document)
        {
            return DocumentService.NotFound();
        }

        var line = await db.DocumentRegistrations.AsNoTracking().FirstOrDefaultAsync(r => r.DocumentId == document.Id, cancellationToken);
        if (visibility.IsGuest)
        {
            return new DocumentRegistrationStateDto(line is null ? null : new RegistrationDetailsDto(line.Index, line.RegisteredOn), document.AwaitsRegistration, CanRegister: false, CanChange: false, [], SuggestedJournalId: null);
        }

        var scope = await desk.GetScopeAsync(cancellationToken);
        var isRegistrar = scope.Contains(document.OrganizationUnitId);
        var journals = isRegistrar && document.MayBeRegistered
            ? await desk.ListJournalsAsync(document.OrganizationUnitId, document.Flow == DocumentFlow.Incoming, cancellationToken)
            : [];
        var suggested = journals.Count == 0
            ? null
            : await db.DocumentTypes.Where(t => t.Id == document.DocumentTypeId).Select(static t => t.JournalId).FirstOrDefaultAsync(cancellationToken);
        return new DocumentRegistrationStateDto(
            line is null ? null : await DescribeAsync(line, cancellationToken),
            document.AwaitsRegistration,
            journals.Count > 0,
            isRegistrar && line is not null,
            journals,
            journals.Any(j => j.Id == suggested) ? suggested : null);
    }

    /// <summary>
    /// What a line of a journal says, with the names of the journal and the registrar.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The details.</returns>
    private async Task<RegistrationDetailsDto> DescribeAsync(DocumentRegistration line, CancellationToken cancellationToken)
    {
        var journal = await db.RegistrationJournals.AsNoTracking()
            .Where(j => j.Id == line.JournalId)
            .Select(static j => new { j.Name, j.IsBuiltIn })
            .FirstAsync(cancellationToken);
        var registrar = line.RegisteredById is { } id ? await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken) : null;
        return new RegistrationDetailsDto(
            line.Index,
            line.RegisteredOn,
            line.JournalId,
            RegistrationJournalNames.Display(journal.Name, journal.IsBuiltIn),
            line.Flow,
            registrar is null ? null : new UserRefDto(registrar.Id, registrar.FullName, registrar.PhotoId),
            line.CorrespondentId,
            line.CorrespondentName,
            line.CorrespondentNumber,
            line.CorrespondentDate,
            line.Way,
            line.Summary,
            line.SheetCount,
            line.AnnexCount);
    }
}
