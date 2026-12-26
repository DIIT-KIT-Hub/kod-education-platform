using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The files in a bucket of an S3-compatible storage. Only encrypted bytes leave the server: a file is written into a
/// temporary file of its ciphertext first, so its size is known and a failure before the upload leaves nothing in the
/// bucket; then one request puts it whole, or — from the threshold on — an upload in parts that is completed or aborted.
/// The access key is the configured one alone: the SDK is given no chance to look for others in the environment.
/// </summary>
internal sealed class S3BlobStore : IBlobStore, IDisposable
{
    /// <summary>
    /// The size of a part of a large upload (kept in memory while it is sent).
    /// </summary>
    private const int PartSize = 16 * 1024 * 1024;

    /// <summary>
    /// How many objects are deleted or copied at once.
    /// </summary>
    private const int Parallelism = 8;

    /// <summary>
    /// The client.
    /// </summary>
    private readonly AmazonS3Client _client;

    /// <summary>
    /// The bucket.
    /// </summary>
    private readonly string _bucket;

    /// <summary>
    /// What every object's name begins with (empty, or ending with a slash).
    /// </summary>
    private readonly string _prefix;

    /// <summary>
    /// The folder of the ciphertext on its way to the bucket.
    /// </summary>
    private readonly string _spool;

    /// <summary>
    /// The size from which a file is uploaded in parts.
    /// </summary>
    private readonly long _threshold;

    /// <summary>
    /// How long one request may take.
    /// </summary>
    private readonly TimeSpan _timeout;

    /// <summary>
    /// Initializes a new instance of the <see cref="S3BlobStore"/> class.
    /// </summary>
    /// <param name="options">The settings (checked: <see cref="S3Options.FindProblems"/>).</param>
    /// <param name="spool">The folder of the ciphertext on its way to the bucket.</param>
    /// <param name="http">Creates the HTTP clients (null: the SDK's own; a test brings its storage).</param>
    public S3BlobStore(S3Options options, string spool, HttpClientFactory? http = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _bucket = options.Bucket;
        _prefix = options.Prefix.Length == 0 ? string.Empty : options.Prefix.TrimEnd('/') + "/";
        _spool = spool;
        _threshold = options.MultipartThresholdMegabytes * 1024L * 1024;
        _timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        var config = new AmazonS3Config
        {
            ServiceURL = options.ServiceUrl,
            AuthenticationRegion = options.Region,
            ForcePathStyle = options.ForcePathStyle,
            IgnoreConfiguredEndpointUrls = true,
            MaxErrorRetry = 2,
            Timeout = _timeout,

            // The checksums newer than the protocol are refused by some compatible storages; every upload is signed with
            // the SHA-256 of its bytes instead, and what comes back is authenticated by its own encryption.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        };
        if (http is not null)
        {
            config.HttpClientFactory = http;
        }

        _client = new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), config);
    }

    /// <summary>
    /// What an operator calls a place in the bucket.
    /// </summary>
    /// <param name="name">A name or a prefix.</param>
    /// <returns>Its address (no secret in it).</returns>
    public string AddressOf(string name) => $"s3://{_bucket}/{_prefix}{name}";

    /// <inheritdoc />
    public void Dispose() => _client.Dispose();

    /// <inheritdoc />
    public async Task WriteAsync(string name, bool replace, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        if (!Directory.Exists(_spool))
        {
            DurableMoves.CreatePrivateFolder(_spool);
        }

        var temporary = Path.Combine(_spool, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + BlobNames.TemporarySuffix);
        await using var content = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        await write(content, cancellationToken);
        await content.FlushAsync(cancellationToken);
        try
        {
            await UploadAsync(name, content, cancellationToken);
        }
        catch when (!replace)
        {
            // The storage may have taken the object and only its answer been lost.
            await TryRemoveAsync(name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<Stream?> OpenReadAsync(string name, CancellationToken cancellationToken)
    {
        var block = new byte[S3ReadStream.FirstBlock];
        try
        {
            return new S3ReadStream(this, name, block, await ReadRangeAsync(name, 0, block, null, cancellationToken));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a part of an object whole.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="offset">Where the part begins.</param>
    /// <param name="target">Where it goes; its size is the part's.</param>
    /// <param name="version">The version it must be of (null: whichever there is).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was read.</returns>
    /// <exception cref="FileNotFoundException">When the object is missing.</exception>
    /// <exception cref="StorageUnavailableException">When the storage failed, or the object is of another version.</exception>
    public Task<S3Range> ReadRangeAsync(string name, long offset, Memory<byte> target, string? version, CancellationToken cancellationToken)
        => RunAsync(
            "read a file",
            async token =>
            {
                var request = new GetObjectRequest { BucketName = _bucket, Key = _prefix + name, ByteRange = new ByteRange(offset, offset + target.Length - 1) };
                if (version is not null)
                {
                    request.EtagToMatch = version;
                }

                try
                {
                    using var response = await _client.GetObjectAsync(request, token);
                    var length = LengthOf(response, offset);
                    var count = (int)Math.Min(target.Length, length - offset);
                    await response.ResponseStream.ReadExactlyAsync(target[..count], token);
                    return new S3Range(count, length, response.ETag);
                }
                catch (AmazonS3Exception exception) when (offset == 0 && exception.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    // An empty object has no range; no file of the cabinet is one, so its reader refuses it.
                    return new S3Range(0, 0, string.Empty);
                }
            },
            cancellationToken);

    /// <inheritdoc />
    public async Task<BlobInfo?> FindAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            return await RunAsync(
                "look a file up",
                async token =>
                {
                    var found = await _client.GetObjectMetadataAsync(new GetObjectMetadataRequest { BucketName = _bucket, Key = _prefix + name }, token);
                    return new BlobInfo(name, found.ContentLength, MomentOf(found.LastModified));
                },
                cancellationToken);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string name, CancellationToken cancellationToken)
    {
        // A change of the key may be putting a copy in the file's place (FileKeyRotation.RewriteObjectAsync): the copy goes
        // between two deletions of the file, so one put in place before is deleted by the second, and one put there later
        // finds its copy gone and takes the file back out.
        await RemoveAsync(name, cancellationToken);
        if (!BlobNames.IsTemporary(name))
        {
            await RemoveAsync(name + BlobNames.RekeySuffix, cancellationToken);
            await RemoveAsync(name, cancellationToken);
        }
    }

    /// <inheritdoc />
    public Task CopyAsync(string source, string target, CancellationToken cancellationToken)
        => RunAsync(
            "copy a file",
            token => _client.CopyObjectAsync(new CopyObjectRequest { SourceBucket = _bucket, SourceKey = _prefix + source, DestinationBucket = _bucket, DestinationKey = _prefix + target }, token),
            cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<BlobInfo> ListAsync(string prefix, CancellationToken cancellationToken)
        => ListPagesAsync(prefix, null, cancellationToken);

    /// <inheritdoc />
    public async IAsyncEnumerable<BlobInfo> ListInOrderAsync(string prefix, string? after, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The protocol promises the order of the names in UTF-8, which for the cabinet's names is the ordinal one.
        var last = after;
        await foreach (var item in ListPagesAsync(prefix, after, cancellationToken))
        {
            // A storage that does not know where to begin lists from the start: what was seen before is passed over.
            if (after is not null && string.CompareOrdinal(item.Name, after) <= 0)
            {
                continue;
            }

            if (last is not null && string.CompareOrdinal(item.Name, last) <= 0)
            {
                throw new StorageUnavailableException("The object storage does not list the files in the order of their names.");
            }

            last = item.Name;
            yield return item;
        }
    }

    /// <summary>
    /// Asks the bucket for one name, which shows that it answers this access key.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="IOException">When it does not.</exception>
    public Task CheckAsync(CancellationToken cancellationToken)
        => RunAsync("answer", token => _client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = _bucket, Prefix = _prefix, MaxKeys = 1 }, token), cancellationToken);

    /// <summary>
    /// Deletes one object and nothing else.
    /// </summary>
    /// <param name="name">The name (a missing one is no failure).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RemoveAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            await RunAsync("delete a file", token => _client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = _bucket, Key = _prefix + name }, token), cancellationToken);
        }
        catch (FileNotFoundException)
        {
            // Some storages say so; it is what was asked for.
        }
    }

    /// <summary>
    /// Brings an object whole into a file.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="target">The file: emptied first, at its start afterwards.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when there is no such object (any more).</returns>
    /// <exception cref="StorageUnavailableException">When it does not come whole.</exception>
    public async Task<bool> DownloadAsync(string name, FileStream target, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            target.SetLength(0);
            try
            {
                await using var source = await OpenReadAsync(name, cancellationToken);
                if (source is null)
                {
                    return false;
                }

                await source.CopyToAsync(target, cancellationToken);
                if (target.Length != source.Length)
                {
                    throw new StorageUnavailableException("The object storage did not send the whole file.");
                }

                target.Position = 0;
                return true;
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (StorageUnavailableException) when (attempt < 3)
            {
                // Perhaps written again with another key while it was read: once more from the start.
            }
        }
    }

    /// <summary>
    /// Whether any object's name begins with a prefix.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<bool> HoldsAsync(string prefix, CancellationToken cancellationToken)
    {
        await using var objects = ListAsync(prefix, cancellationToken).GetAsyncEnumerator(cancellationToken);
        return await objects.MoveNextAsync();
    }

    /// <summary>
    /// Deletes every object whose name begins with a prefix, page by page; cut off, it goes on when run again.
    /// </summary>
    /// <param name="prefix">The prefix (never empty).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="StorageUnavailableException">When something is left.</exception>
    public async Task RemoveAllAsync(string prefix, CancellationToken cancellationToken)
    {
        await ForEachAsync(prefix, (item, token) => RemoveAsync(item.Name, token), cancellationToken);
        if (await HoldsAsync(prefix, cancellationToken))
        {
            throw new StorageUnavailableException($"Files are left under {AddressOf(prefix)} after they were deleted.");
        }
    }

    /// <summary>
    /// Gives every object under a prefix another one: copied, then deleted, one by one, so a cut leaves each under one of
    /// the two and running it again goes on.
    /// </summary>
    /// <param name="from">The prefix.</param>
    /// <param name="to">The other prefix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task MoveAllAsync(string from, string to, CancellationToken cancellationToken)
        => ForEachAsync(
            from,
            async (item, token) =>
            {
                await CopyAsync(item.Name, to + item.Name[from.Length..], token);
                await RemoveAsync(item.Name, token);
            },
            cancellationToken);

    /// <summary>
    /// Does something with every object under a prefix, several at once.
    /// </summary>
    /// <param name="prefix">The prefix (never empty).</param>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task ForEachAsync(string prefix, Func<BlobInfo, CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        return Parallel.ForEachAsync(
            ListAsync(prefix, cancellationToken),
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (item, token) => await work(item, token));
    }

    /// <summary>
    /// Uploads every file of a folder under a prefix.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="prefix">The prefix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files there are.</returns>
    /// <exception cref="StorageUnavailableException">When the bucket does not list each with its size afterwards.</exception>
    public async Task<int> UploadFolderAsync(string folder, string prefix, CancellationToken cancellationToken)
    {
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(file => prefix + Path.GetRelativePath(folder, file).Replace('\\', '/'), static file => new FileInfo(file).Length, StringComparer.Ordinal);
        await Parallel.ForEachAsync(
            files.Keys,
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (name, token) =>
            {
                await using var content = new FileStream(Path.Combine(folder, name[prefix.Length..]), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
                await UploadAsync(name, content, token);
            });
        var found = 0;
        await foreach (var item in ListAsync(prefix, cancellationToken))
        {
            if (files.TryGetValue(item.Name, out var size) && size == item.Size)
            {
                found++;
            }
        }

        return found == files.Count
            ? found
            : throw new StorageUnavailableException($"The bucket lists {found} of the {files.Count} files uploaded to {AddressOf(prefix)}.");
    }

    /// <summary>
    /// The size of the whole object an answer brings a part of.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="offset">Where the part asked for begins.</param>
    /// <returns>The size.</returns>
    /// <exception cref="StorageUnavailableException">When the answer is of another part.</exception>
    private static long LengthOf(GetObjectResponse response, long offset)
    {
        if (ContentRangeHeaderValue.TryParse(response.ContentRange, out var range) && range is { From: { } from, Length: { } length } && from == offset)
        {
            return length;
        }

        // A storage that ignores ranges answers with the whole object: fine for its beginning only.
        return offset == 0 && string.IsNullOrEmpty(response.ContentRange)
            ? response.ContentLength
            : throw new StorageUnavailableException("The object storage answered with another part of the file than asked.");
    }

    /// <summary>
    /// The moment the storage names.
    /// </summary>
    /// <param name="modified">The moment, if it names one.</param>
    /// <returns>The moment; without one, now — nothing counts as old then.</returns>
    private static DateTimeOffset MomentOf(DateTime? modified)
        => modified is { } moment ? new DateTimeOffset(moment.ToUniversalTime()) : TimeProvider.System.GetUtcNow();

    /// <summary>
    /// Lists the files page by page.
    /// </summary>
    /// <param name="prefix">What their names begin with.</param>
    /// <param name="after">The name the list is to begin after (null: from the first).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files, in the order of the storage.</returns>
    /// <exception cref="StorageUnavailableException">When the storage leaves a list unfinished.</exception>
    private async IAsyncEnumerable<BlobInfo> ListPagesAsync(string prefix, string? after, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string? next = null;
        do
        {
            var request = new ListObjectsV2Request { BucketName = _bucket, Prefix = _prefix + prefix, ContinuationToken = next };
            if (after is not null)
            {
                request.StartAfter = _prefix + after;
            }

            var page = await RunAsync("list the files", token => _client.ListObjectsV2Async(request, token), cancellationToken);
            foreach (var item in page.S3Objects ?? [])
            {
                yield return new BlobInfo(item.Key[_prefix.Length..], item.Size ?? 0, MomentOf(item.LastModified));
            }

            next = page.IsTruncated == true ? page.NextContinuationToken : null;
            if (page.IsTruncated == true && string.IsNullOrEmpty(next))
            {
                // A list cut short must not pass for a whole one: a backup or a restore would lose the rest.
                throw new StorageUnavailableException("The object storage did not list every file.");
            }
        }
        while (next is not null);
    }

    /// <summary>
    /// Uploads a file of a known size from its start.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="content">The file (left open).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task UploadAsync(string name, FileStream content, CancellationToken cancellationToken)
    {
        content.Position = 0;
        if (content.Length >= _threshold)
        {
            await UploadPartsAsync(name, content, cancellationToken);
            return;
        }

        var request = new PutObjectRequest
        {
            BucketName = _bucket,
            Key = _prefix + name,
            InputStream = content,
            AutoCloseStream = false,
            ContentType = "application/octet-stream",

            // The body is signed whole by its SHA-256, which every compatible storage checks.
            UseChunkEncoding = false,
        };
        await RunAsync("store a file", token => _client.PutObjectAsync(request, token), cancellationToken);
    }

    /// <summary>
    /// Uploads a large file in parts; the object appears when the last step succeeds, and a failure aborts the upload.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="content">The file, at its start.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task UploadPartsAsync(string name, FileStream content, CancellationToken cancellationToken)
    {
        var key = _prefix + name;
        var begun = await RunAsync(
            "begin an upload",
            token => _client.InitiateMultipartUploadAsync(new InitiateMultipartUploadRequest { BucketName = _bucket, Key = key, ContentType = "application/octet-stream" }, token),
            cancellationToken);
        try
        {
            List<UploadPartResponse> parts = [];
            var buffer = new byte[PartSize];
            int read;
            while ((read = await content.ReadAtLeastAsync(buffer, PartSize, throwOnEndOfStream: false, cancellationToken)) > 0)
            {
                using var part = new MemoryStream(buffer, 0, read, writable: false);
                var request = new UploadPartRequest
                {
                    BucketName = _bucket,
                    Key = key,
                    UploadId = begun.UploadId,
                    PartNumber = parts.Count + 1,
                    PartSize = read,
                    InputStream = part,
                    UseChunkEncoding = false,
                };
                parts.Add(await RunAsync("store a part of a file", token => _client.UploadPartAsync(request, token), cancellationToken));
            }

            var complete = new CompleteMultipartUploadRequest { BucketName = _bucket, Key = key, UploadId = begun.UploadId };
            complete.AddPartETags(parts);
            await RunAsync("complete an upload", token => _client.CompleteMultipartUploadAsync(complete, token), cancellationToken);
        }
        catch
        {
            try
            {
                await RunAsync("abort an upload", token => _client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest { BucketName = _bucket, Key = key, UploadId = begun.UploadId }, token), CancellationToken.None);
            }
            catch (IOException)
            {
                // The bucket's rule for incomplete uploads removes the parts (docs: the lifecycle); the first failure counts.
            }

            throw;
        }
    }

    /// <summary>
    /// Deletes an object whose upload failed, as far as the storage answers.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>A task.</returns>
    private async Task TryRemoveAsync(string name)
    {
        try
        {
            await RemoveAsync(name, CancellationToken.None);
        }
        catch (IOException)
        {
            // Nothing refers to the object; the first failure counts.
        }
    }

    /// <summary>
    /// Sends one request within the time limit and gives its failures one shape.
    /// </summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="operation">What is asked for (after "did not").</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the storage answered.</returns>
    private async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> request, CancellationToken cancellationToken)
    {
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(_timeout);
        try
        {
            return await request(limited.Token);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound && exception.ErrorCode is not ("NoSuchBucket" or "NoSuchUpload"))
        {
            throw new FileNotFoundException("The stored file does not exist.", exception);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            throw new StorageUnavailableException("The stored object changed while it was read.", exception);
        }
        catch (AmazonServiceException exception)
        {
            throw new StorageUnavailableException(string.Create(CultureInfo.InvariantCulture, $"The object storage did not {operation}: {exception.ErrorCode ?? "no answer"} ({(int)exception.StatusCode})."), exception);
        }
        catch (Exception exception) when (exception is AmazonClientException or HttpRequestException or EndOfStreamException or TimeoutException
            || (exception is IOException and not (StorageUnavailableException or FileNotFoundException))
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new StorageUnavailableException($"The object storage did not {operation}: no whole answer in time.", exception);
        }
    }
}
