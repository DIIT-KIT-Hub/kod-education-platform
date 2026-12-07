using System.Collections.Frozen;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Holds the current trust list. On first use it loads the last downloaded copy (<see cref="TrustListOptions.CacheFolder"/>)
/// or, when there is none yet, the copy bundled with the application (<c>wwwroot/lib/eusign/data</c>);
/// <see cref="TrustListRefreshService"/> replaces it with fresh files from the official source, unless they bring a CA
/// certificate nobody trusted before: such a list is held in <c>pending/</c> until the operator approves it
/// (<see cref="ApproveAsync"/>, the operator command <c>trust-list</c>), and the approved fingerprints are kept in
/// <c>approved-certificates.txt</c> (review R3-N01).
/// </summary>
/// <param name="environment">The host environment.</param>
/// <param name="options">The signing options.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TrustListStore(
    IWebHostEnvironment environment,
    IOptions<SigningOptions> options,
    ILogger<TrustListStore> logger)
{
    /// <summary>
    /// The provider list file name.
    /// </summary>
    private const string ProvidersFile = "CAs.json";

    /// <summary>
    /// The certificate bundle file name.
    /// </summary>
    private const string CertificatesFile = "CACertificates.p7b";

    /// <summary>
    /// The folder (inside the cache folder) of a downloaded list held for the operator's approval.
    /// </summary>
    private const string PendingFolderName = "pending";

    /// <summary>
    /// The file (in the cache folder) of the certificates the operator approved: a SHA-256 fingerprint per line, lines
    /// starting with <c>#</c> say when and what.
    /// </summary>
    private const string ApprovedFile = "approved-certificates.txt";

    /// <summary>
    /// Serializes the first load and the replacements.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The fingerprints of the copy shipped with the application (read once).
    /// </summary>
    private readonly Lazy<FrozenSet<string>> _bundled = new(() => Bundled(environment, logger));

    /// <summary>
    /// The current snapshot.
    /// </summary>
    private TrustList? _current;

    /// <summary>
    /// The held list (read from disk on first use).
    /// </summary>
    private TrustList? _pending;

    /// <summary>
    /// Whether the held list was read from disk.
    /// </summary>
    private bool _pendingRead;

    /// <summary>
    /// Gets the current trust list.
    /// </summary>
    public TrustList Current => Volatile.Read(ref _current) ?? LoadInitial();

    /// <summary>
    /// Gets the downloaded list held for the operator's approval, if any (gone as soon as its folder is: approved or
    /// dropped by another process).
    /// </summary>
    public TrustList? Pending
    {
        get
        {
            lock (_gate)
            {
                if (!_pendingRead)
                {
                    _pending = TryLoad(PendingFolder, out var held) ? held : null;
                    _pendingRead = true;
                }

                if (_pending is not null && !Directory.Exists(PendingFolder))
                {
                    _pending = null;
                }

                return _pending;
            }
        }
    }

    /// <summary>
    /// Gets the folder with the last downloaded copy.
    /// </summary>
    private string CacheFolder => Path.GetFullPath(options.Value.TrustList.CacheFolder, environment.ContentRootPath);

    /// <summary>
    /// Gets the folder of the held list.
    /// </summary>
    private string PendingFolder => Path.Combine(CacheFolder, PendingFolderName);

    /// <summary>
    /// The tag of a list the operator names to approve it: the SHA-256 of its certificate bundle.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>The lower-case hex tag.</returns>
    public static string TagOf(TrustList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return list.CertificatesETag.Trim('"');
    }

    /// <summary>
    /// The certificates of a downloaded list nobody trusted before: neither in the copy shipped with the application,
    /// nor in the current list, nor approved by the operator (review R3-N01). A list that brings any is held.
    /// </summary>
    /// <param name="list">The downloaded list.</param>
    /// <returns>Their fingerprints (empty: the list may become current).</returns>
    public IReadOnlySet<string> Unknown(TrustList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var known = new HashSet<string>(Current.Fingerprints, StringComparer.Ordinal);
        known.UnionWith(_bundled.Value);
        known.UnionWith(ReadApproved());
        return list.Fingerprints.Where(fingerprint => !known.Contains(fingerprint)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Stores a newer trust list on disk (atomically) and makes it current; a held list goes away (this one supersedes
    /// it).
    /// </summary>
    /// <param name="list">The validated trust list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the list is saved.</returns>
    public async Task ReplaceAsync(TrustList list, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(list);
        await WriteAsync(CacheFolder, list, cancellationToken);
        lock (_gate)
        {
            Volatile.Write(ref _current, list);
            DropPending();
        }
    }

    /// <summary>
    /// Holds a downloaded list that brings unknown certificates until the operator approves it; the current list stays.
    /// </summary>
    /// <param name="list">The validated trust list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the list is saved.</returns>
    public async Task HoldAsync(TrustList list, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(list);
        await WriteAsync(PendingFolder, list, cancellationToken);
        lock (_gate)
        {
            _pending = list;
            _pendingRead = true;
        }
    }

    /// <summary>
    /// Forgets the held list (the source publishes the current list again).
    /// </summary>
    public void ForgetPending()
    {
        lock (_gate)
        {
            DropPending();
        }
    }

    /// <summary>
    /// Approves the held list: its unknown certificates are written to the approved ones, then it becomes current.
    /// </summary>
    /// <param name="tag">The tag of the list as the operator reviewed it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approved list and the certificates it brought, or <see langword="null"/> when no list with that tag
    /// waits.</returns>
    public async Task<(TrustList List, IReadOnlyList<X509Certificate2> Approved)?> ApproveAsync(string tag, CancellationToken cancellationToken)
    {
        if (Pending is not { } pending || !string.Equals(TagOf(pending), tag?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var approved = pending.CertificatesWith(Unknown(pending));
        var lines = new StringBuilder();
        foreach (var certificate in approved)
        {
            lines.Append(CultureInfo.InvariantCulture, $"# {DateTimeOffset.UtcNow:u} {certificate.Subject.ReplaceLineEndings(" ")}\n{TrustList.Fingerprint(certificate)}\n");
        }

        Directory.CreateDirectory(CacheFolder);
        await File.AppendAllTextAsync(Path.Combine(CacheFolder, ApprovedFile), lines.ToString(), cancellationToken);
        await ReplaceAsync(pending, cancellationToken);
        return (pending, approved);
    }

    /// <summary>
    /// The fingerprints of the copy shipped with the application.
    /// </summary>
    /// <param name="environment">The host environment.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The fingerprints (empty without a valid copy).</returns>
    private static FrozenSet<string> Bundled(IWebHostEnvironment environment, ILogger logger)
    {
        var folder = Path.Combine(environment.WebRootPath ?? string.Empty, "lib", "eusign", "data");
        return TryLoad(folder, logger, out var list) ? list!.Fingerprints : FrozenSet<string>.Empty;
    }

    /// <summary>
    /// Writes a list's files into a folder.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="list">The list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when both files are written.</returns>
    private static async Task WriteAsync(string folder, TrustList list, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        await WriteAtomicallyAsync(Path.Combine(folder, CertificatesFile), list.Certificates, cancellationToken);
        await WriteAtomicallyAsync(Path.Combine(folder, ProvidersFile), list.Providers, cancellationToken);
    }

    /// <summary>
    /// Writes a file through a temporary file so readers never see a partial file.
    /// </summary>
    /// <param name="path">The target path.</param>
    /// <param name="content">The content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the file is replaced.</returns>
    private static async Task WriteAtomicallyAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, content, cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Logs the loaded list.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="providers">The number of providers.</param>
    /// <param name="certificates">The number of certificates.</param>
    /// <param name="updatedAt">When the list was obtained.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Trust list loaded: {Providers} providers, {Certificates} CA certificates, obtained {UpdatedAt}")]
    private static partial void LogLoaded(ILogger logger, int providers, int certificates, DateTimeOffset updatedAt);

    /// <summary>
    /// Logs a rejected copy.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="reason">The reason.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignoring the trust list in {Folder}: {Reason}")]
    private static partial void LogInvalidCopy(ILogger logger, string folder, string reason);

    /// <summary>
    /// Tries to load a trust list from a folder.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="logger">The logger (a damaged copy is logged).</param>
    /// <param name="list">The trust list.</param>
    /// <returns><see langword="true"/> when both files exist and are valid.</returns>
    private static bool TryLoad(string folder, ILogger logger, out TrustList? list)
    {
        list = null;
        var providersPath = Path.Combine(folder, ProvidersFile);
        var certificatesPath = Path.Combine(folder, CertificatesFile);
        if (!File.Exists(providersPath) || !File.Exists(certificatesPath))
        {
            return false;
        }

        var updatedAt = new DateTimeOffset(File.GetLastWriteTimeUtc(providersPath), TimeSpan.Zero);
        if (TrustList.TryCreate(File.ReadAllBytes(providersPath), File.ReadAllBytes(certificatesPath), updatedAt, out list, out var error))
        {
            return true;
        }

        LogInvalidCopy(logger, folder, error);
        return false;
    }

    /// <summary>
    /// Tries to load a trust list from a folder.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="list">The trust list.</param>
    /// <returns><see langword="true"/> when both files exist and are valid.</returns>
    private bool TryLoad(string folder, out TrustList? list) => TryLoad(folder, logger, out list);

    /// <summary>
    /// The fingerprints the operator approved.
    /// </summary>
    /// <returns>The fingerprints.</returns>
    private HashSet<string> ReadApproved()
    {
        var path = Path.Combine(CacheFolder, ApprovedFile);
        return File.Exists(path)
            ? File.ReadLines(path).Select(static line => line.Trim()).Where(static line => line.Length > 0 && !line.StartsWith('#')).ToHashSet(StringComparer.Ordinal)
            : [];
    }

    /// <summary>
    /// Drops the held list (it became current or a newer list supersedes it). Called under the gate.
    /// </summary>
    private void DropPending()
    {
        _pending = null;
        _pendingRead = true;
        if (Directory.Exists(PendingFolder))
        {
            Directory.Delete(PendingFolder, recursive: true);
        }
    }

    /// <summary>
    /// Loads the last downloaded copy or the bundled one.
    /// </summary>
    /// <returns>The trust list.</returns>
    private TrustList LoadInitial()
    {
        lock (_gate)
        {
            if (_current is { } loaded)
            {
                return loaded;
            }

            if (!TryLoad(CacheFolder, out var list) && !TryLoad(Path.Combine(environment.WebRootPath, "lib", "eusign", "data"), out list))
            {
                throw new InvalidOperationException("No valid trust list (CAs.json, CACertificates.p7b) is available.");
            }

            LogLoaded(logger, list!.ProviderCount, list.CertificateCount, list.UpdatedAt);
            Volatile.Write(ref _current, list);
            return list;
        }
    }
}
