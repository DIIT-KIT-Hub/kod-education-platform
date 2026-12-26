using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using System.Xml.Linq;
using Amazon.Runtime;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// An S3-compatible storage in the memory of the test, under the real client of the SDK: put, get with a range and
/// <c>If-Match</c>, head, delete, copy, list (version 2, pages of <see cref="PageSize"/>) and multipart uploads. It does
/// not check signatures, so it says nothing about what a real storage accepts.
/// </summary>
internal sealed class FakeObjectStorage : HttpMessageHandler
{
    /// <summary>
    /// The bucket.
    /// </summary>
    public const string Bucket = "odc-files";

    /// <summary>
    /// The namespace of the protocol's documents.
    /// </summary>
    private static readonly XNamespace Xml = "http://s3.amazonaws.com/doc/2006-03-01/";

    /// <summary>
    /// The multipart uploads begun and neither completed nor aborted, their parts by number.
    /// </summary>
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, byte[]>> _uploads = new();

    /// <summary>
    /// Gets the objects by their full key.
    /// </summary>
    public ConcurrentDictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the requests answered, as method, path and query.
    /// </summary>
    public ConcurrentQueue<string> Requests { get; } = new();

    /// <summary>
    /// Gets how many multipart uploads are unfinished.
    /// </summary>
    public int UnfinishedUploads => _uploads.Count;

    /// <summary>
    /// Gets or sets how many names a page of a list holds.
    /// </summary>
    public int PageSize { get; set; } = 1000;

    /// <summary>
    /// Gets or sets a value indicating whether a list always begins with the first name, whatever it is asked to begin after.
    /// </summary>
    public bool IgnoresStartAfter { get; set; }

    /// <summary>
    /// Gets or sets which requests are refused (403, which the client does not repeat).
    /// </summary>
    public Func<HttpRequestMessage, bool> Refuse { get; set; } = static _ => false;

    /// <summary>
    /// Gets or sets what happens right after a request was carried out.
    /// </summary>
    public Action<HttpRequestMessage> Then { get; set; } = static _ => { };

    /// <summary>
    /// The cabinet's client of this storage.
    /// </summary>
    /// <param name="spool">The folder of the ciphertext on its way.</param>
    /// <param name="thresholdMegabytes">From which size a file goes up in parts.</param>
    /// <returns>The store.</returns>
    public S3BlobStore Open(string spool, int thresholdMegabytes = 64)
        => new(
            new S3Options
            {
                ServiceUrl = "https://storage.test",
                Bucket = Bucket,
                AccessKey = "test-access",
                SecretKey = "test-secret",
                ForcePathStyle = true,
                Prefix = "odc",
                MultipartThresholdMegabytes = thresholdMegabytes,
            },
            spool,
            new Factory(this));

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var uri = request.RequestUri!;
        Requests.Enqueue($"{request.Method} {uri.PathAndQuery}");
        if (Refuse(request))
        {
            return Error(HttpStatusCode.Forbidden, "AccessDenied");
        }

        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var key = Uri.UnescapeDataString(uri.AbsolutePath)[(Bucket.Length + 1)..].TrimStart('/');
        var query = HttpUtility.ParseQueryString(uri.Query);
        var answer = Answer(request, key, query["uploadId"], uri.Query is "?uploads" or "?uploads=", query, body);
        answer.RequestMessage = request;
        Then(request);
        return answer;
    }

    /// <summary>
    /// The entity tag of a content.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <returns>The tag in quotes.</returns>
    private static string TagOf(byte[] content) => $"\"{Convert.ToHexStringLower(SHA256.HashData(content))[..32]}\"";

    /// <summary>
    /// An answer with a document.
    /// </summary>
    /// <param name="root">The document's root.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Document(XElement root)
        => new(HttpStatusCode.OK) { Content = new StringContent(root.ToString(), Encoding.UTF8, "application/xml") };

    /// <summary>
    /// A refusal.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="code">The protocol's code.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Error(HttpStatusCode status, string code)
        => new(status) { Content = new StringContent($"<Error><Code>{code}</Code><Message>{code}</Message></Error>", Encoding.UTF8, "application/xml") };

    /// <summary>
    /// Carries a request out.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="key">The object's key (empty: the bucket).</param>
    /// <param name="upload">The multipart upload it names.</param>
    /// <param name="begins">Whether it begins one.</param>
    /// <param name="query">The query.</param>
    /// <param name="body">The body.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Answer(HttpRequestMessage request, string key, string? upload, bool begins, System.Collections.Specialized.NameValueCollection query, byte[] body)
    {
        if (request.Method == HttpMethod.Get && key.Length == 0)
        {
            return List(query);
        }

        if (request.Method == HttpMethod.Get || request.Method == HttpMethod.Head)
        {
            return Get(request, key);
        }

        if (request.Method == HttpMethod.Post)
        {
            return begins ? Begin(key) : Complete(key, upload!);
        }

        if (request.Method == HttpMethod.Delete)
        {
            if (upload is null)
            {
                Objects.TryRemove(key, out _);
            }
            else
            {
                _uploads.TryRemove(upload, out _);
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent) { Content = new ByteArrayContent([]) };
        }

        if (request.Headers.TryGetValues("x-amz-copy-source", out var sources))
        {
            var source = Uri.UnescapeDataString(sources.Single()).TrimStart('/')[(Bucket.Length + 1)..];
            if (!Objects.TryGetValue(source, out var copied))
            {
                return Error(HttpStatusCode.NotFound, "NoSuchKey");
            }

            Objects[key] = copied;
            return Document(new XElement(Xml + "CopyObjectResult", new XElement(Xml + "ETag", TagOf(copied))));
        }

        if (upload is null)
        {
            Objects[key] = body;
        }
        else
        {
            _uploads[upload][int.Parse(query["partNumber"]!, CultureInfo.InvariantCulture)] = body;
        }

        var stored = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
        stored.Headers.ETag = new EntityTagHeaderValue(TagOf(body));
        return stored;
    }

    /// <summary>
    /// Answers with an object or a range of it.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="key">The object's key.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Get(HttpRequestMessage request, string key)
    {
        if (!Objects.TryGetValue(key, out var content))
        {
            return Error(HttpStatusCode.NotFound, "NoSuchKey");
        }

        if (request.Headers.TryGetValues("If-Match", out var expected) && expected.Single().Trim('"') != TagOf(content).Trim('"'))
        {
            return Error(HttpStatusCode.PreconditionFailed, "PreconditionFailed");
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK);
        var part = content;
        if (request.Method == HttpMethod.Get && request.Headers.Range?.Ranges.Single() is { From: { } from, To: { } to })
        {
            if (from >= content.Length)
            {
                return Error(HttpStatusCode.RequestedRangeNotSatisfiable, "InvalidRange");
            }

            var last = Math.Min(to, content.Length - 1);
            part = content[(int)from..((int)last + 1)];
            response.StatusCode = HttpStatusCode.PartialContent;
            response.Content = new ByteArrayContent(part);
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, last, content.Length);
        }
        else
        {
            response.Content = new ByteArrayContent(part);
        }

        response.Headers.ETag = new EntityTagHeaderValue(TagOf(content));
        response.Content.Headers.LastModified = TimeProvider.System.GetUtcNow();
        return response;
    }

    /// <summary>
    /// Lists a page of the objects; the token of the next one is the last name of this.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage List(System.Collections.Specialized.NameValueCollection query)
    {
        var after = query["continuation-token"] ?? (IgnoresStartAfter ? null : query["start-after"]) ?? string.Empty;
        var size = Math.Min(PageSize, int.Parse(query["max-keys"] ?? "1000", CultureInfo.InvariantCulture));
        var names = Objects.Keys
            .Where(name => name.StartsWith(query["prefix"] ?? string.Empty, StringComparison.Ordinal) && string.CompareOrdinal(name, after) > 0)
            .Order(StringComparer.Ordinal)
            .ToList();
        var page = names.Take(size).ToList();
        var result = new XElement(
            Xml + "ListBucketResult",
            new XElement(Xml + "Name", Bucket),
            new XElement(Xml + "KeyCount", page.Count),
            new XElement(Xml + "IsTruncated", names.Count > page.Count ? "true" : "false"),
            page.Where(Objects.ContainsKey).Select(name => new XElement(
                Xml + "Contents",
                new XElement(Xml + "Key", name),
                new XElement(Xml + "LastModified", "2026-03-09T10:00:00.000Z"),
                new XElement(Xml + "Size", Objects[name].Length))));
        if (names.Count > page.Count)
        {
            result.Add(new XElement(Xml + "NextContinuationToken", page[^1]));
        }

        return Document(result);
    }

    /// <summary>
    /// Begins a multipart upload.
    /// </summary>
    /// <param name="key">The object's key.</param>
    /// <returns>The answer with its identifier.</returns>
    private HttpResponseMessage Begin(string key)
    {
        var upload = Guid.NewGuid().ToString("N");
        _uploads[upload] = new ConcurrentDictionary<int, byte[]>();
        return Document(new XElement(Xml + "InitiateMultipartUploadResult", new XElement(Xml + "Bucket", Bucket), new XElement(Xml + "Key", key), new XElement(Xml + "UploadId", upload)));
    }

    /// <summary>
    /// Completes a multipart upload.
    /// </summary>
    /// <param name="key">The object's key.</param>
    /// <param name="upload">The upload.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Complete(string key, string upload)
    {
        if (!_uploads.TryRemove(upload, out var parts))
        {
            return Error(HttpStatusCode.NotFound, "NoSuchUpload");
        }

        Objects[key] = [.. parts.OrderBy(static part => part.Key).SelectMany(static part => part.Value)];
        return Document(new XElement(Xml + "CompleteMultipartUploadResult", new XElement(Xml + "Key", key), new XElement(Xml + "ETag", TagOf(Objects[key]))));
    }

    /// <summary>
    /// Gives the SDK this storage instead of the network.
    /// </summary>
    /// <param name="storage">The storage.</param>
    private sealed class Factory(FakeObjectStorage storage) : HttpClientFactory
    {
        /// <inheritdoc />
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(storage, disposeHandler: false);
    }
}
