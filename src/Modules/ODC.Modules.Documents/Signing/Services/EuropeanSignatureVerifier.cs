using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Validation;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies a signature made with a certificate issued in the EU: the cabinet's own verifier with the trust of
/// <see cref="EuropeanTrust"/> in the place of the Ukrainian trust list and without the national library (ADR 0015).
/// </summary>
/// <remarks>
/// What the validation tool concludes is told in its own words; no text here says that a signature is recognized, valid or
/// qualified in the cabinet's own name.
/// </remarks>
/// <param name="validator">The client of the validation service.</param>
/// <param name="settings">Its settings.</param>
/// <param name="pdfInspection">The bounds of reading a PDF.</param>
/// <param name="xadesInspection">The bounds of reading XML.</param>
internal sealed class EuropeanSignatureVerifier(IEuropeanValidator validator, IOptions<EuropeanValidationOptions> settings, PdfInspection pdfInspection, XadesInspection xadesInspection) : IEuropeanSignatureVerifier
{
    /// <summary>
    /// The code of the answer while the validation service gives no conclusion.
    /// </summary>
    public const string UnavailableCode = "european_validation_unavailable";

    /// <summary>
    /// The code of the refusal of a signature the validation tool did not conclude to be a qualified one.
    /// </summary>
    public const string NotConfirmedCode = "european_signature_not_confirmed";

    /// <summary>
    /// The verifier's refusal of a level below the route's: the signature's own shortcoming, or a time-stamp the tool did not confirm.
    /// </summary>
    private const string LevelCode = "signature_level";

    /// <summary>
    /// When to try again after the service gave no conclusion.
    /// </summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The refusals of the verifier that are the trust's: whatever else it refuses is told as it is.
    /// </summary>
    private static readonly HashSet<string> TrustCodes = new(StringComparer.Ordinal)
    {
        "certificate_untrusted", "certificate_revoked", "certificate_status_unknown", "signature_timestamp_untrusted", LevelCode,
    };

    /// <summary>
    /// The answer while the service gives no conclusion: nothing is decided about the file or the person.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Unavailable() => new(
        UnavailableCode,
        Texts.T("Служба перевірки за довірчими списками ЄС зараз не відповідає, тому підпис не перевірено. Спробуйте ще раз трохи пізніше: файл підписувати заново не потрібно."),
        ErrorType.Unavailable)
    {
        RetryAfter = RetryAfter,
    };

    /// <inheritdoc />
    public async Task<Result<EuropeanVerification>> VerifyAsync(SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!validator.IsConfigured)
        {
            return Unavailable();
        }

        var trust = new EuropeanTrust(validator, evidence.Signed, TimeSpan.FromSeconds(settings.Value.TimeoutSeconds));
        var verifier = new DocumentSignatureVerifier(trust, NoNationalSignatures.Instance, pdfInspection, xadesInspection);
        var verified = await verifier.VerifyAsync(evidence with { International = true }, cancellationToken);
        if (verified.IsSuccess)
        {
            // The verifier trusts no signature without asking about its certificate; one that was not asked about is not taken.
            return trust is { Confirmed: { } finding, ListsAt: { } listsAt }
                ? new EuropeanVerification(verified.Value with { Check = SignatureCheck.European }, finding, listsAt)
                : NotConfirmed(null);
        }

        if (trust.Failure is { } failure)
        {
            return failure == EuropeanValidationResult.Refused
                ? Error.Validation(Texts.T("Засіб перевірки за довірчими списками ЄС не зміг перевірити цей файл. Переконайтеся, що файл підписано у форматі, який задав автор, і спробуйте ще раз."), NotConfirmedCode)
                : Unavailable();
        }

        if (!TrustCodes.Contains(verified.Error.Code))
        {
            return verified.Error;
        }

        if (trust.MayPassLater)
        {
            return Unavailable();
        }

        // A level the signature itself lacks is told as it is; a refusal of trust never in the words of the Ukrainian trust list,
        // also when the tool said nothing of this very certificate.
        return trust.Denied is null && string.Equals(verified.Error.Code, LevelCode, StringComparison.Ordinal) ? verified.Error : NotConfirmed(trust.Denied);
    }

    /// <summary>
    /// The refusal of a signature the tool did not conclude to be a qualified one, with the tool's own words.
    /// </summary>
    /// <param name="words">The words, or <see langword="null"/> when it gave none about this signature.</param>
    /// <returns>The error.</returns>
    private static Error NotConfirmed(string? words) => Error.Validation(
        words is null
            ? Texts.T("Перевірка за довірчими списками ЄС не дала висновку про цей підпис, тому його не прийнято.")
            : Texts.T("Перевірка за довірчими списками ЄС не дала висновку, що це кваліфікований електронний підпис, тому його не прийнято. Висновок засобу перевірки: {0}.", words),
        NotConfirmedCode);
}
