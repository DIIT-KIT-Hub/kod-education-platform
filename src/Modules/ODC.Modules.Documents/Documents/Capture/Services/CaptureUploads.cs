using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Options;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Reads a file a person has chosen before its document is saved. The same checks as of a file to keep come first; the file
/// itself is never stored, and is checked again when the document is saved.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="options">The settings.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="reader">Reads the text.</param>
/// <param name="capture">Makes the proposals.</param>
internal sealed class CaptureUploads(ICurrentUser currentUser, IOptions<CaptureOptions> options, UploadScan scan, CaptureReader reader, DocumentCapture capture)
{
    /// <summary>
    /// Reads the file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="recognize">Whether the words of a scan are to be recognized.</param>
    /// <param name="latest">The latest day the document may have, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The proposals.</returns>
    public async Task<Result<CaptureDto>> ReadAsync(FileUpload file, bool recognize, DateOnly? latest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!options.Value.Enabled)
        {
            return CaptureErrors.Off();
        }

        if (DocumentFileRules.ResolveDocumentType(file.FileName) is null)
        {
            return Error.Validation(Texts.T("Цей тип файлу не підтримується."));
        }

        if (file.Length > DocumentFileRules.MaxDocumentSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", DocumentFileRules.MaxDocumentSize / 1024 / 1024));
        }

        if (!await FileSignatures.MatchesAsync(file.Content, file.FileName, cancellationToken))
        {
            return FileSignatures.Mismatch(file.FileName);
        }

        if (await scan.RefuseAsync(file, "document", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        file.Content.Position = 0;
        var reading = await reader.ReadAsync(me, file.FileName, _ => Task.FromResult(file.Content), recognize, recognized: null, cancellationToken);
        return reading.IsSuccess ? await capture.ProposeAsync(reading.Value, latest, cancellationToken) : reading.Error;
    }
}
