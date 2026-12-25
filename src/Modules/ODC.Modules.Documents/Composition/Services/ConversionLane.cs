using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Composition.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// The lane of the server in which templates are read, filled in and made PDFs: few at once whoever asks, since each takes
/// memory and a processor. Whoever gets no turn in time is told to try again.
/// </summary>
/// <param name="turns">How many at once.</param>
/// <param name="wait">How long one waits for a turn.</param>
internal sealed class ConversionLane(int turns, TimeSpan wait) : SigningLane(turns, wait)
{
    /// <summary>
    /// The error code of a busy lane.
    /// </summary>
    public const string ConversionBusyCode = "conversion_busy";

    /// <summary>
    /// Initializes a new instance of the <see cref="ConversionLane"/> class by the settings, with ten seconds of waiting.
    /// </summary>
    /// <param name="options">The settings.</param>
    public ConversionLane(IOptions<ConversionOptions> options)
        : this(options.Value.Concurrent, TimeSpan.FromSeconds(10))
    {
    }

    /// <summary>
    /// The refusal of a busy lane.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Busy()
        => new(ConversionBusyCode, Texts.T("Сервер зараз формує інші документи. Спробуйте ще раз за хвилину."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(10) };
}
