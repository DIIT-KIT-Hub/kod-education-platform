using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Capture.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The lane of the server in which files are read for proposals: few at once whoever asks, and one of each person, whose
/// place covers the recognition of a scan too. Its own lane, so the indexing never keeps a person waiting.
/// </summary>
/// <param name="turns">How many files are read at once.</param>
/// <param name="wait">How long a request waits for its turn.</param>
internal sealed class CaptureLane(int turns, TimeSpan wait) : SigningLane(turns, wait)
{
    /// <summary>
    /// The error code of a busy lane.
    /// </summary>
    public const string CaptureBusyCode = "capture_busy";

    /// <summary>
    /// The people whose files are being read.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, byte> _people = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="CaptureLane"/> class by the settings, with five seconds of waiting.
    /// </summary>
    /// <param name="options">The settings.</param>
    public CaptureLane(IOptions<CaptureOptions> options)
        : this(options.Value.Concurrency, TimeSpan.FromSeconds(5))
    {
    }

    /// <summary>
    /// The refusal of a busy lane; the card is filled in by hand meanwhile.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Busy()
        => new(CaptureBusyCode, Texts.T("Кабінет зараз читає інші файли. Спробуйте ще раз за хвилину або заповніть картку самостійно."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(10) };

    /// <summary>
    /// Takes the one place of a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>The place (dispose it to give it back), or <see langword="null"/> while another file of theirs is read.</returns>
    public IDisposable? Begin(Guid person) => _people.TryAdd(person, 0) ? new Place(_people, person) : null;

    /// <summary>
    /// The place of a person.
    /// </summary>
    /// <param name="people">The people whose files are being read.</param>
    /// <param name="person">The person.</param>
    private sealed class Place(ConcurrentDictionary<Guid, byte> people, Guid person) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => people.TryRemove(person, out _);
    }
}
