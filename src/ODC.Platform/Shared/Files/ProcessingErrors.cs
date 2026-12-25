using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Shared.Files;

/// <summary>
/// The refusals of work the processing service does (<c>Processing:Url</c>).
/// </summary>
public static class ProcessingErrors
{
    /// <summary>
    /// The error code of a service that does not work.
    /// </summary>
    public const string UnavailableCode = "processing_unavailable";

    /// <summary>
    /// The service does not answer or answers something the cabinet does not accept: 503, to be tried again.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Unavailable()
        => new(UnavailableCode, Texts.T("Обробка файлів тимчасово недоступна. Спробуйте ще раз за хвилину."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(30) };
}
