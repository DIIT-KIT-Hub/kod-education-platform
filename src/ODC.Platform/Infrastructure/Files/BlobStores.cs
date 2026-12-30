using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The store of the private files the settings choose (<c>Storage:Provider</c>), and the other one for the operator's
/// <c>storage copy</c>. The client of the object storage lives as long as the application.
/// </summary>
public sealed class BlobStores
{
    /// <summary>
    /// The folder, under the private root, of what is on its way: ciphertext going to the object storage, files being made.
    /// </summary>
    private const string SpoolFolder = "spool";

    /// <summary>
    /// Creates the client of the object storage when it is first needed.
    /// </summary>
    private readonly Lazy<S3BlobStore> _s3;

    /// <summary>
    /// Initializes a new instance of the <see cref="BlobStores"/> class.
    /// </summary>
    /// <param name="storage">The storage settings.</param>
    /// <param name="s3">The settings of the object storage.</param>
    /// <param name="environment">The host environment.</param>
    public BlobStores(IOptions<StorageOptions> storage, IOptions<S3Options> s3, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(s3);
        ArgumentNullException.ThrowIfNull(environment);
        IsFolder = storage.Value.Provider != StorageProvider.S3;
        Folder = new FolderBlobStore(StorageOptions.RootOf(storage.Value, environment));
        _s3 = new Lazy<S3BlobStore>(() =>
        {
            var problems = s3.Value.FindProblems(environment.IsDevelopment());
            return problems.Count == 0
                ? new S3BlobStore(s3.Value, SpoolRoot)
                : throw new InvalidOperationException(string.Join(" ", problems));
        });
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BlobStores"/> class with stores made already.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="s3">The object storage in use (null: the folder is).</param>
    internal BlobStores(FolderBlobStore folder, S3BlobStore? s3)
    {
        IsFolder = s3 is null;
        Folder = folder;
        _s3 = new Lazy<S3BlobStore>(() => s3 ?? throw new InvalidOperationException("No object storage is configured (Storage:S3)."));
    }

    /// <summary>
    /// Gets a value indicating whether the files are in the folder.
    /// </summary>
    public bool IsFolder { get; }

    /// <summary>
    /// Gets the folder of what is on its way.
    /// </summary>
    internal string SpoolRoot => Path.Combine(Folder.Root, SpoolFolder);

    /// <summary>
    /// Gets the store in use.
    /// </summary>
    internal IBlobStore Current => IsFolder ? Folder : S3;

    /// <summary>
    /// Gets the object storage while it is the store in use, else <see langword="null"/>: what moves whole folders asks it.
    /// </summary>
    internal S3BlobStore? Objects => IsFolder ? null : S3;

    /// <summary>
    /// Gets the folder, in use or not.
    /// </summary>
    internal FolderBlobStore Folder { get; }

    /// <summary>
    /// Gets the object storage, in use or not.
    /// </summary>
    /// <exception cref="InvalidOperationException">When its settings are missing or wrong.</exception>
    internal S3BlobStore S3 => _s3.Value;

    /// <summary>
    /// Checks that the store in use answers.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the object storage does not (the disk is measured by <see cref="Shared.Files.IStorageSpace"/>).</returns>
    public async Task<bool> AnswersAsync(CancellationToken cancellationToken)
    {
        if (Objects is not { } objects)
        {
            return true;
        }

        try
        {
            await objects.CheckAsync(cancellationToken);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// The folder alone, for a class built without the choice of the settings.
    /// </summary>
    /// <param name="storage">The storage settings.</param>
    /// <param name="environment">The host environment.</param>
    /// <returns>The stores.</returns>
    internal static BlobStores OfFolder(IOptions<StorageOptions> storage, IHostEnvironment environment)
        => new(new FolderBlobStore(StorageOptions.RootOf(storage.Value, environment)), null);
}
