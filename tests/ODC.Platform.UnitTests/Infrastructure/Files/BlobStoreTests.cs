using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// What both stores of the private files promise (the folder, and the object storage against <see cref="FakeObjectStorage"/>),
/// and what the object storage alone has to: pages, ranges, parts, failures in the middle.
/// </summary>
public sealed class BlobStoreTests : IDisposable
{
    /// <summary>
    /// The folder of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The object storage.
    /// </summary>
    private readonly FakeObjectStorage _storage = new();

    /// <summary>
    /// The stores opened.
    /// </summary>
    private readonly List<S3BlobStore> _opened = [];

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        _opened.ForEach(static store => store.Dispose());
        _storage.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData(StorageProvider.Folder)]
    [InlineData(StorageProvider.S3)]
    public async Task A_file_is_written_found_read_copied_listed_and_deleted(StorageProvider provider)
    {
        var store = Open(provider);
        var content = Bytes(700_000);
        await WriteAsync(store, "orgs/a/documents/1", content);
        await store.CopyAsync("orgs/a/documents/1", "orgs/a/documents/2", Token);
        await WriteAsync(store, "orgs/b/documents/1", [1]);

        Assert.Equal(content.Length, (await store.FindAsync("orgs/a/documents/1", Token))!.Size);
        Assert.Equal(content, await ReadAsync(store, "orgs/a/documents/2"));
        Assert.Equal(["orgs/a/documents/1", "orgs/a/documents/2"], await NamesAsync(store, "orgs/a/"));

        await store.DeleteAsync("orgs/a/documents/1", Token);
        await store.DeleteAsync("orgs/a/documents/1", Token);

        Assert.Null(await store.FindAsync("orgs/a/documents/1", Token));
        Assert.Null(await store.OpenReadAsync("orgs/a/documents/1", Token));
        Assert.Equal(["orgs/a/documents/2"], await NamesAsync(store, "orgs/a/"));
    }

    [Theory]
    [InlineData(StorageProvider.Folder)]
    [InlineData(StorageProvider.S3)]
    public async Task A_part_of_a_file_is_read_from_its_place(StorageProvider provider)
    {
        var store = Open(provider);
        var content = Bytes(3_000_000);
        await WriteAsync(store, "platform/tickets/1", content);

        await using var stream = (await store.OpenReadAsync("platform/tickets/1", Token))!;
        stream.Position = 2_500_000;
        var part = new byte[1000];
        await stream.ReadExactlyAsync(part, Token);

        Assert.Equal(content.Length, stream.Length);
        Assert.Equal(content[2_500_000..2_501_000], part);
    }

    [Theory]
    [InlineData(StorageProvider.Folder)]
    [InlineData(StorageProvider.S3)]
    public async Task A_write_that_fails_leaves_nothing(StorageProvider provider)
    {
        var store = Open(provider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.WriteAsync(
            "orgs/a/documents/1",
            replace: false,
            static async (target, token) =>
            {
                await target.WriteAsync(new byte[100_000], token);
                throw new InvalidOperationException();
            },
            Token));

        Assert.Empty(await NamesAsync(store, "orgs/"));
        Assert.Empty(_folder.Files());
    }

    [Fact]
    public async Task A_list_goes_through_every_page()
    {
        _storage.PageSize = 3;
        var store = Open(StorageProvider.S3);
        for (var i = 0; i < 10; i++)
        {
            await WriteAsync(store, $"orgs/a/{i}", [1]);
        }

        Assert.Equal(10, (await NamesAsync(store, "orgs/a/")).Count);
    }

    [Theory]
    [InlineData(StorageProvider.Folder, false)]
    [InlineData(StorageProvider.S3, false)]
    [InlineData(StorageProvider.S3, true)]
    public async Task Files_are_listed_in_the_order_of_their_names_after_any_name(StorageProvider provider, bool ignoresStart)
    {
        _storage.PageSize = 2;
        _storage.IgnoresStartAfter = ignoresStart;
        var store = Open(provider);

        // A folder stands where its content does: "a.x" before "a/…" before "a0".
        string[] names = ["orgs/a.x", "orgs/a/1/9", "orgs/a/10", "orgs/a/2/1", "orgs/a0", "orgs/b/1"];
        foreach (var name in Enumerable.Reverse(names))
        {
            await WriteAsync(store, name, [1]);
        }

        await WriteAsync(store, "platform/1", [1]);

        for (var i = 0; i <= names.Length; i++)
        {
            var rest = store.ListInOrderAsync("orgs/", i == 0 ? null : names[i - 1], Token).Select(static file => file.Name);
            Assert.Equal(names[i..], await rest.ToListAsync(Token));
        }

        // A name that is gone by now is a place to go on from too.
        Assert.Equal(names[3..], await store.ListInOrderAsync("orgs/", "orgs/a/10x", Token).Select(static file => file.Name).ToListAsync(Token));
        Assert.Empty(await store.ListInOrderAsync("missing/", null, Token).ToListAsync(Token));
    }

    [Fact]
    public async Task A_part_does_not_bring_the_whole_file()
    {
        var store = Open(StorageProvider.S3);
        await WriteAsync(store, "orgs/a/1", Bytes(5_000_000));
        _storage.Requests.Clear();

        await using var stream = (await store.OpenReadAsync("orgs/a/1", Token))!;
        stream.Position = 4_000_000;
        await stream.ReadExactlyAsync(new byte[10], Token);

        Assert.Equal(2, _storage.Requests.Count(static request => request.StartsWith("GET", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_large_file_goes_up_in_parts()
    {
        var store = Open(StorageProvider.S3, threshold: 0);
        var content = Bytes(20 * 1024 * 1024);

        await WriteAsync(store, "orgs/a/1", content);

        Assert.Equal(content, await ReadAsync(store, "orgs/a/1"));
        Assert.Equal(2, _storage.Requests.Count(static request => request.Contains("partNumber=", StringComparison.Ordinal)));
        Assert.Equal(0, _storage.UnfinishedUploads);
    }

    [Fact]
    public async Task An_upload_cut_off_in_the_middle_is_aborted_and_leaves_no_object()
    {
        var store = Open(StorageProvider.S3, threshold: 0);
        _storage.Refuse = static request => request.RequestUri!.Query.Contains("partNumber=2", StringComparison.Ordinal);

        await Assert.ThrowsAsync<StorageUnavailableException>(() => WriteAsync(store, "orgs/a/1", Bytes(20 * 1024 * 1024)));

        Assert.Empty(_storage.Objects);
        Assert.Equal(0, _storage.UnfinishedUploads);
    }

    [Fact]
    public async Task A_storage_that_refuses_is_never_a_missing_file()
    {
        var store = Open(StorageProvider.S3);
        await WriteAsync(store, "orgs/a/1", [1]);
        _storage.Refuse = static _ => true;

        await Assert.ThrowsAsync<StorageUnavailableException>(() => store.OpenReadAsync("orgs/a/1", Token));
        await Assert.ThrowsAsync<StorageUnavailableException>(() => store.FindAsync("orgs/a/1", Token));
        await Assert.ThrowsAsync<StorageUnavailableException>(() => NamesAsync(store, "orgs/"));
    }

    [Fact]
    public async Task An_object_replaced_while_it_is_read_is_an_error_not_a_mixture()
    {
        var store = Open(StorageProvider.S3);
        await WriteAsync(store, "orgs/a/1", Bytes(2_000_000));
        await using var stream = (await store.OpenReadAsync("orgs/a/1", Token))!;
        await WriteAsync(store, "orgs/a/1", new byte[2_000_000]);

        stream.Position = 1_500_000;

        await Assert.ThrowsAsync<StorageUnavailableException>(async () => await stream.ReadExactlyAsync(new byte[10], Token));
    }

    [Fact]
    public async Task Everything_under_a_prefix_is_deleted_and_nothing_beside_it()
    {
        _storage.PageSize = 2;
        var store = OpenObjects(64);
        foreach (var name in new[] { "orgs/a/1", "orgs/a/2", "orgs/a/3", "orgs/ab/1", "platform/1" })
        {
            await WriteAsync(store, name, [1]);
        }

        await store.RemoveAllAsync("orgs/a/", Token);

        Assert.Equal(["orgs/ab/1", "platform/1"], await NamesAsync(store, string.Empty));
    }

    [Fact]
    public void Wrong_settings_are_named()
    {
        var options = new S3Options { ServiceUrl = "http://storage.example.org", Bucket = "Files", MultipartThresholdMegabytes = 1 };

        Assert.Equal(4, options.FindProblems(development: true).Count);
        Assert.Empty(new S3Options { ServiceUrl = "https://storage.example.org", Bucket = "odc-files", AccessKey = "a", SecretKey = "s" }.FindProblems(development: false));
    }

    /// <summary>
    /// Some bytes that repeat late.
    /// </summary>
    /// <param name="count">How many.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Bytes(int count)
    {
        var bytes = new byte[count];
        new Random(7).NextBytes(bytes);
        return bytes;
    }

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="name">Its name.</param>
    /// <param name="content">Its content.</param>
    /// <returns>A task.</returns>
    private static Task WriteAsync(IBlobStore store, string name, byte[] content)
        => store.WriteAsync(name, replace: true, (target, token) => target.WriteAsync(content, token).AsTask(), Token);

    /// <summary>
    /// Reads a file whole.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="name">Its name.</param>
    /// <returns>Its content.</returns>
    private static async Task<byte[]> ReadAsync(IBlobStore store, string name)
    {
        await using var stream = (await store.OpenReadAsync(name, Token))!;
        var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Token);
        return copy.ToArray();
    }

    /// <summary>
    /// Lists the names under a prefix.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="prefix">The prefix.</param>
    /// <returns>The names in order.</returns>
    private static async Task<List<string>> NamesAsync(IBlobStore store, string prefix)
    {
        List<string> names = [];
        await foreach (var file in store.ListAsync(prefix, Token))
        {
            names.Add(file.Name);
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>
    /// Opens a store of the test.
    /// </summary>
    /// <param name="provider">Which.</param>
    /// <param name="threshold">From how many megabytes a file goes up in parts.</param>
    /// <returns>The store.</returns>
    private IBlobStore Open(StorageProvider provider, int threshold = 64) => provider == StorageProvider.Folder ? new FolderBlobStore(_folder.Path) : OpenObjects(threshold);

    /// <summary>
    /// Opens the object storage.
    /// </summary>
    /// <param name="threshold">From how many megabytes a file goes up in parts.</param>
    /// <returns>The store.</returns>
    private S3BlobStore OpenObjects(int threshold)
    {
        var store = _storage.Open(Path.Combine(_folder.Path, "spool"), threshold);
        _opened.Add(store);
        return store;
    }
}
