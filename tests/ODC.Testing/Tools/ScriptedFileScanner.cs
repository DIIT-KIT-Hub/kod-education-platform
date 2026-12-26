using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;

namespace ODC.Testing.Tools;

/// <summary>
/// A malware scanner that answers what the test says and remembers what it was given.
/// </summary>
internal sealed class ScriptedFileScanner : IFileScanner
{
    /// <inheritdoc />
    public bool IsConfigured { get; set; } = true;

    /// <summary>Gets or sets the answer about every file.</summary>
    public ScanResult Answer { get; set; } = ScanResult.Clean;

    /// <summary>Gets or sets a value indicating whether the scanner answers a ping.</summary>
    public bool Answers { get; set; } = true;

    /// <summary>Gets or sets what the scanner says of its version (null: no answer).</summary>
    public ScannerVersion? Version { get; set; }

    /// <summary>Gets the scanned files: the kind and the content.</summary>
    public List<(string Kind, byte[] Content)> Scanned { get; } = [];

    /// <summary>
    /// An upload scan without a scanner, for a service built by hand.
    /// </summary>
    /// <returns>The scan.</returns>
    public static UploadScan Off() => new(
        new ScriptedFileScanner { IsConfigured = false },
        Options.Create(new AntivirusOptions()),
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        new OrganizationContext(),
        new LogThrottle(TimeProvider.System),
        TimeProvider.System,
        NullLogger<UploadScan>.Instance);

    /// <inheritdoc />
    public async Task<ScanResult> ScanAsync(Stream content, long length, string kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        Scanned.Add((kind, copy.ToArray()));
        return Answer;
    }

    /// <inheritdoc />
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(Answers);

    /// <inheritdoc />
    public Task<ScannerVersion?> FindVersionAsync(CancellationToken cancellationToken) => Task.FromResult(Version);
}
