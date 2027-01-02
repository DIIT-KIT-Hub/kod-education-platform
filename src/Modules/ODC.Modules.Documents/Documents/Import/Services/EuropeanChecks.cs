using System.Globalization;
using System.Net.Mime;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Validation;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// Has imported files checked by the trusted lists of the EU (<see cref="IEuropeanValidator"/>), for the signatures whose issuer
/// the Ukrainian list does not name. It fails no import: without a service, or when it gives no conclusion, the check is
/// recorded as not made. One instance serves one request, whose checks share one time limit.
/// </summary>
/// <param name="validator">The service.</param>
/// <param name="options">How long the checks of a request may take.</param>
/// <param name="storage">The private storage.</param>
/// <param name="time">The clock.</param>
internal sealed class EuropeanChecks(IEuropeanValidator validator, IOptions<EuropeanValidationOptions> options, IFileStorage storage, TimeProvider time)
{
    /// <summary>
    /// The least time worth asking with.
    /// </summary>
    private static readonly TimeSpan LeastTime = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long the checks of this request took so far.
    /// </summary>
    private TimeSpan _spent;

    /// <summary>
    /// Whether the service did not answer in this request: the other files do not wait for it again.
    /// </summary>
    private bool _isDown;

    /// <summary>
    /// Tells the check for the audit trail: numbers only.
    /// </summary>
    /// <param name="import">The import.</param>
    /// <returns>The end of the details; empty when no signature was to be checked.</returns>
    public static string Describe(DocumentImport import)
    {
        ArgumentNullException.ThrowIfNull(import);
        var states = import.Signatures.Select(static s => s.EuropeanCheck).OfType<EuropeanCheckState>().GroupBy(static s => s).OrderBy(static g => g.Key).ToList();
        return states.Count == 0
            ? string.Empty
            : $"; EU lists: {string.Join(", ", states.Select(static g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}: {g.Count()}")))}";
    }

    /// <summary>
    /// Checks a file the cabinet inspected.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="signatures">What the cabinet found, in the order of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The conclusions with the reports, or that there are none.</returns>
    public async Task<EuropeanCheckResult> CheckAsync(SignedContainer source, IReadOnlyList<ImportedSignatureFindings> signatures, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(signatures);
        var asked = signatures.Index().Where(static s => s.Item.AsksEuropeanLists).ToDictionary(static s => s.Index + 1, static s => s.Item.ValueSha256);
        if (asked.Count == 0)
        {
            return new EuropeanCheckResult(new EuropeanCheck(new Dictionary<int, EuropeanFindings?>()), null);
        }

        var validation = await AskAsync(source, cancellationToken);
        var found = asked.ToDictionary(
            static s => s.Key,
            s => s.Value is { } digest && validation?.Signatures.FirstOrDefault(v => v.SignatureSha256 == digest) is { } finding ? Read(finding) : null);
        var check = new EuropeanCheck(found);

        // Reports that speak of none of the signatures asked about are not kept.
        return new EuropeanCheckResult(check, check.IsMade ? validation : null);
    }

    /// <summary>
    /// Stores the reports of a check that was made.
    /// </summary>
    /// <param name="result">The check.</param>
    /// <param name="keys">Takes the keys of the stored files, so a save that fails can delete them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files; none when the check was not made.</returns>
    public async Task<IReadOnlyDictionary<EuropeanReportKind, StoredFile>> StoreAsync(EuropeanCheckResult result, ICollection<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(keys);
        var stored = new Dictionary<EuropeanReportKind, StoredFile>();
        if (result.Validation is not { } validation)
        {
            return stored;
        }

        (EuropeanReportKind Kind, string Name, string Type, byte[] Content)[] reports =
        [
            (EuropeanReportKind.Etsi, "eu-trusted-lists-etsi-report.xml", MediaTypeNames.Application.Xml, validation.EtsiReport),
            (EuropeanReportKind.Pdf, "eu-trusted-lists-report.pdf", MediaTypeNames.Application.Pdf, validation.PdfReport),
        ];
        foreach (var (kind, name, type, content) in reports)
        {
            using var stream = new MemoryStream(content, writable: false);
            var blob = await storage.SaveAsync(stream, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
            keys.Add(blob.StorageKey);
            stored.Add(kind, new StoredFile(name, type, blob.Size, blob.Sha256, blob.StorageKey));
        }

        return stored;
    }

    /// <summary>
    /// Takes a conclusion over in the tool's own words.
    /// </summary>
    /// <param name="finding">The conclusion.</param>
    /// <returns>The same as the import keeps it.</returns>
    private static EuropeanFindings Read(EuropeanFinding finding)
    {
        var source = finding.TimeSource switch
        {
            EuropeanTimeSource.TimeStamp => ImportTimeSource.TimeStamp,
            EuropeanTimeSource.Claimed => ImportTimeSource.SignatureAttribute,
            _ => ImportTimeSource.None,
        };
        return new EuropeanFindings(finding.Indication, finding.SubIndication, finding.Qualification, finding.Level, finding.SigningTime?.ToUniversalTime(), source);
    }

    /// <summary>
    /// Asks the service within what is left of the request's time.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its answer, or <see langword="null"/>.</returns>
    private async Task<EuropeanValidation?> AskAsync(SignedContainer source, CancellationToken cancellationToken)
    {
        var left = TimeSpan.FromSeconds(options.Value.TimeoutSeconds) - _spent;
        if (!validator.IsConfigured || _isDown || left < LeastTime)
        {
            return null;
        }

        var started = time.GetTimestamp();
        var original = source.Original is { } beside ? beside.Content.AsMemory() : ReadOnlyMemory<byte>.Empty;
        var answer = await validator.ValidateAsync(source.Content, original, left, cancellationToken);
        _spent += time.GetElapsedTime(started);
        _isDown = answer.Result == EuropeanValidationResult.Unavailable;
        return answer.Validation;
    }
}
