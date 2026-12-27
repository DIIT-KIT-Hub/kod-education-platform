using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Options;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentCapture;

/// <summary>
/// Reads the file for whoever fills in the card. A guest, a participant and whoever sees a corrected document only as it was
/// sent get none.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">What of a document the user reads.</param>
/// <param name="visibility">Which documents the user sees and how.</param>
/// <param name="registration">Whose documents the user registers.</param>
/// <param name="storage">The private files.</param>
/// <param name="options">The settings.</param>
/// <param name="reader">Reads the text.</param>
/// <param name="capture">Makes the proposals.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetDocumentCaptureHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentAccess access,
    DocumentVisibility visibility,
    RegistrationDesk registration,
    IFileStorage storage,
    IOptions<CaptureOptions> options,
    CaptureReader reader,
    DocumentCapture capture,
    TimeProvider timeProvider) : IRequestHandler<GetDocumentCaptureQuery, Result<CaptureDto>>
{
    /// <inheritdoc />
    public async Task<Result<CaptureDto>> HandleAsync(GetDocumentCaptureQuery request, CancellationToken cancellationToken)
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

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.SentVersion).FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        if (visibility.IsGuest || !await FillsInAsync(document, me, cancellationToken) || await visibility.FindShownVersionAsync(document, cancellationToken) is not null)
        {
            return CaptureErrors.NotYours();
        }

        var file = document.File;
        var recognized = await db.DocumentTexts.AsNoTracking()
            .Where(t => t.DocumentId == document.Id && t.FileSha256 == file.Sha256 && t.Source == DocumentTextSource.Recognized)
            .Select(static t => t.Text)
            .FirstOrDefaultAsync(cancellationToken);
        var reading = await reader.ReadAsync(me, file.FileName, ct => storage.OpenReadAsync(file.StorageKey, ct), request.Recognize, recognized, cancellationToken);
        DateOnly? latest = document.Flow == DocumentFlow.Incoming ? DeadlineRules.DayOf(timeProvider.GetUtcNow()) : null;
        return reading.IsSuccess ? await capture.ProposeAsync(reading.Value, latest, cancellationToken) : reading.Error;
    }

    /// <summary>
    /// Whether the current user fills in the card: its author, or whoever registers the documents of its unit.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="me">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they do.</returns>
    private async Task<bool> FillsInAsync(Document document, Guid me, CancellationToken cancellationToken)
        => document.AuthorId == me
            || (currentUser.Has(Permissions.Documents.Register) && (await registration.GetScopeAsync(cancellationToken)).Contains(document.OrganizationUnitId));
}
