using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Options;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentChecks;

/// <summary>
/// Looks for the requisites in the file's own text, never in a recognized one, and compares what people entered with the
/// contracts and the other documents. It only advises: nothing asks it before a document is sent.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">What of a document the user reads.</param>
/// <param name="visibility">Which documents the user sees and how.</param>
/// <param name="desk">Whether the user manages the document.</param>
/// <param name="storage">The private files.</param>
/// <param name="options">The settings.</param>
/// <param name="reader">Reads the text.</param>
/// <param name="contracts">Compares with the contracts.</param>
/// <param name="duplicates">Finds the documents it may repeat.</param>
internal sealed class GetDocumentChecksHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentAccess access,
    DocumentVisibility visibility,
    DocumentService desk,
    IFileStorage storage,
    IOptions<CaptureOptions> options,
    CaptureReader reader,
    ContractAmountCheck contracts,
    DuplicateCheck duplicates) : IRequestHandler<GetDocumentChecksQuery, Result<DocumentChecksDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentChecksDto>> HandleAsync(GetDocumentChecksQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!options.Value.Enabled)
        {
            return CaptureErrors.Off();
        }

        if (await access.FindAsync(request.Id, cancellationToken) is null)
        {
            return DocumentService.NotFound();
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes()
            .Include(static d => d.DocumentType)
            .Include(static d => d.SentVersion)
            .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);
        if (document?.DocumentType is not { } type)
        {
            return DocumentService.NotFound();
        }

        if (visibility.IsGuest
            || (document.AuthorId != me && !await desk.MayManageAsync(document, cancellationToken))
            || await visibility.FindShownVersionAsync(document, cancellationToken) is not null)
        {
            return CaptureErrors.NotYours();
        }

        var requisites = RequisiteLists.Of(type.Code);
        var state = CaptureState.Read;
        IReadOnlyList<RequisiteCheckDto> checks = [];
        if (requisites.Count > 0)
        {
            var reading = await reader.ReadAsync(me, document.File.FileName, ct => storage.OpenReadAsync(document.File.StorageKey, ct), recognize: false, recognized: null, cancellationToken);
            if (!reading.IsSuccess)
            {
                return reading.Error;
            }

            (state, checks) = Check(reading.Value, new KnownType(type.Id, type.Name, type.Signs ?? BuiltInTypeSigns.Of(type.Id)), requisites);
        }

        var counterparties = await db.DocumentCounterparties.AsNoTracking().Where(c => c.DocumentId == document.Id).Select(static c => c.CounterpartyId).ToListAsync(cancellationToken);
        return new DocumentChecksDto(
            state,
            checks,
            await contracts.CompareAsync(document, counterparties, cancellationToken),
            await duplicates.FindAsync(document, counterparties, cancellationToken));
    }

    /// <summary>
    /// Looks for the requisites.
    /// </summary>
    /// <param name="reading">What was read; the few words of a scan are not enough to say what it lacks.</param>
    /// <param name="type">The type.</param>
    /// <param name="requisites">What to look for.</param>
    /// <returns>The state of the reading with the outcomes.</returns>
    private static (CaptureState State, IReadOnlyList<RequisiteCheckDto> Checks) Check(CaptureReading reading, KnownType type, IReadOnlyList<Requisite> requisites)
    {
        try
        {
            return (reading.State, Describe(RequisiteChecks.Check(reading.State == CaptureState.Read ? reading.Text : null, type, requisites)));
        }
        catch (RegexMatchTimeoutException)
        {
            return (CaptureState.Failed, Describe(RequisiteChecks.Check(text: null, type, requisites)));
        }
    }

    /// <summary>
    /// The outcomes as they are answered.
    /// </summary>
    /// <param name="outcomes">The outcomes.</param>
    /// <returns>The same in their order.</returns>
    private static IReadOnlyList<RequisiteCheckDto> Describe(IReadOnlyList<(Requisite Requisite, RequisiteOutcome Outcome)> outcomes)
        => [.. outcomes.Select(static o => new RequisiteCheckDto(o.Requisite, o.Outcome))];
}
