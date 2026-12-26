namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// Stands in for the scanner while <c>Storage:Antivirus:Host</c> is empty. <see cref="UploadScan"/> does not ask it; whoever
/// does is told that nothing was scanned, never that a file is clean.
/// </summary>
internal sealed class NoScanner : IFileScanner
{
    /// <inheritdoc />
    public bool IsConfigured => false;

    /// <inheritdoc />
    public Task<ScanResult> ScanAsync(Stream content, long length, string kind, CancellationToken cancellationToken)
        => Task.FromResult(ScanResult.Unavailable("no scanner is configured"));

    /// <inheritdoc />
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    /// <inheritdoc />
    public Task<ScannerVersion?> FindVersionAsync(CancellationToken cancellationToken) => Task.FromResult<ScannerVersion?>(null);
}
