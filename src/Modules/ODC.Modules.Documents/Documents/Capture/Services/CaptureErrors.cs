using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The refusals the addresses of the reading share.
/// </summary>
internal static class CaptureErrors
{
    /// <summary>
    /// The error code of a cabinet that reads no files for proposals.
    /// </summary>
    public const string OffCode = "capture_off";

    /// <summary>
    /// The refusal of a cabinet that reads no files for proposals.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Off() => new(OffCode, Texts.T("Читання даних із файлу вимкнено в цьому кабінеті."), ErrorType.NotFound);

    /// <summary>
    /// The refusal of whoever sees a document but does not fill in its card.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotYours() => Error.Forbidden(Texts.T("Дані з файлу бачить лише той, хто заповнює картку документа."));
}
