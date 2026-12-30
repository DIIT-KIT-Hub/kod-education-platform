using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Holds the current trust list. On first use it loads the last downloaded copy (<see cref="TrustListOptions.CacheFolder"/>)
/// or, when there is none yet, the copy bundled with the application (<c>wwwroot/lib/eusign/data</c>);
/// <see cref="TrustListRefreshService"/> replaces it with fresh files from the official source, unless they bring a CA
/// certificate or a provider's server nobody trusted before (<see cref="TrustDecisions"/>): such a list is held in
/// <c>pending/</c> until the operator approves it (<see cref="PublicApi.TrustListApproval"/>, the operator command
/// <c>trust-list</c>; reviews R3-N01, R3-T06). The approvals themselves live in the master database, so every server
/// takes an approved list; the held copy is this server's own. A process that refreshes nothing itself (a worker) follows
/// the copy another process of the machine keeps: its files are looked at once a minute (review R4-E02).
/// </summary>
/// <param name="environment">The host environment.</param>
/// <param name="options">The signing options.</param>
/// <param name="logger">The logger.</param>
/// <param name="time">The clock (the system's by default).</param>
internal sealed partial class TrustListStore(
    IWebHostEnvironment environment,
    IOptions<SigningOptions> options,
    ILogger<TrustListStore> logger,
    TimeProvider? time = null)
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
    /// How long the files of the last downloaded copy are not looked at again.
    /// </summary>
    private static readonly TimeSpan LookInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>
    /// Serializes the first load and the replacements.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The copy shipped with the application (read once).
    /// </summary>
    private readonly Lazy<TrustList?> _bundled = new(() => TryLoad(BundledFolder(environment), logger, out var list) ? list : null);

    /// <summary>
    /// The current snapshot.
    /// </summary>
    private TrustList? _current;

    /// <summary>
    /// When the files of the last downloaded copy were written, as this process last read or wrote them.
    /// </summary>
    private (DateTime Providers, DateTime Certificates) _written;

    /// <summary>
    /// When the files were last looked at (the timestamp of the clock).
    /// </summary>
    private long _lookedAt;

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
    public TrustList Current
    {
        get
        {
            if (Volatile.Read(ref _current) is not { } current)
            {
                return LoadInitial();
            }

            return _time.GetElapsedTime(Volatile.Read(ref _lookedAt)) < LookInterval ? current : LookAgain();
        }
    }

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
    /// Gets the copy shipped with the application (trusted as it is: it came with the release), if it is valid.
    /// </summary>
    public TrustList? Bundled => _bundled.Value;

    /// <summary>
    /// Gets the folder with the last downloaded copy.
    /// </summary>
    private string CacheFolder => Path.GetFullPath(options.Value.TrustList.CacheFolder, environment.ContentRootPath);

    /// <summary>
    /// Gets the folder of the held list.
    /// </summary>
    private string PendingFolder => Path.Combine(CacheFolder, PendingFolderName);

    /// <summary>
    /// The tag of a list the operator names to approve it: the SHA-256 of the SHA-256 digests of both its files (the
    /// certificate bundle and the provider list), so a list whose servers changed since the review is another list.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>The lower-case hex tag.</returns>
    public static string TagOf(TrustList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(list.CertificatesETag.Trim('"') + list.ProvidersETag.Trim('"'))));
    }

    /// <summary>
    /// The SHA-256 of a list's provider file (lower-case hex), as an approval records it.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>The digest.</returns>
    public static string ProvidersDigestOf(TrustList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return list.ProvidersETag.Trim('"');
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
            _written = WrittenAt();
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
    /// The folder of the copy shipped with the application.
    /// </summary>
    /// <param name="environment">The host environment.</param>
    /// <returns>The folder.</returns>
    private static string BundledFolder(IWebHostEnvironment environment) => Path.Combine(environment.WebRootPath ?? string.Empty, "lib", "eusign", "data");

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
    /// When the files of the last downloaded copy were written (a moment long past for one that is not there).
    /// </summary>
    /// <returns>The moments.</returns>
    private (DateTime Providers, DateTime Certificates) WrittenAt()
        => (File.GetLastWriteTimeUtc(Path.Combine(CacheFolder, ProvidersFile)), File.GetLastWriteTimeUtc(Path.Combine(CacheFolder, CertificatesFile)));

    /// <summary>
    /// Takes the last downloaded copy when another process wrote it since: a damaged one, or one that cannot be read
    /// now, leaves the current list.
    /// </summary>
    /// <returns>The trust list.</returns>
    private TrustList LookAgain()
    {
        lock (_gate)
        {
            if (_time.GetElapsedTime(_lookedAt) < LookInterval)
            {
                return _current!;
            }

            Volatile.Write(ref _lookedAt, _time.GetTimestamp());
            try
            {
                // Asked before the files are read: one written meanwhile is read again in a minute.
                var written = WrittenAt();
                if (written == _written)
                {
                    return _current!;
                }

                if (TryLoad(CacheFolder, out var list) && (list!.ProvidersETag != _current!.ProvidersETag || list.CertificatesETag != _current.CertificatesETag))
                {
                    LogLoaded(logger, list.ProviderCount, list.CertificateCount, list.UpdatedAt);
                    Volatile.Write(ref _current, list);
                }

                _written = written;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogInvalidCopy(logger, CacheFolder, exception.Message);
            }

            return _current!;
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

            Volatile.Write(ref _lookedAt, _time.GetTimestamp());
            _written = WrittenAt();
            if (!TryLoad(CacheFolder, out var list) && !TryLoad(BundledFolder(environment), out list))
            {
                throw new InvalidOperationException("No valid trust list (CAs.json, CACertificates.p7b) is available.");
            }

            LogLoaded(logger, list!.ProviderCount, list.CertificateCount, list.UpdatedAt);
            Volatile.Write(ref _current, list);
            return list;
        }
    }
}
