using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using ODC.Modules.Documents.CaseFiles.Commands.TransferCaseFile;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Queries.DownloadCaseArchive;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The package a case is handed over to an archive with: what it holds, its digests, and who may take it.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class CaseArchiveTests(PostgresDatabase database) : CaseFileTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_package_holds_every_file_and_a_manifest_with_their_digests()
    {
        var (id, _) = await ExpiredAsync(count: 2);
        Assert.True((await Member(Keeper).SendAsync(new TransferCaseFileCommand(id))).IsSuccess);
        Assert.Equal(CaseFileState.Transferred, (await CaseAsync(id)).State);

        using var content = new MemoryStream();
        var download = (await Member(Keeper).SendAsync(new DownloadCaseArchiveQuery(id))).Ok();
        Assert.Equal("case-2026-01-05.zip", download.FileName);
        await download.WriteAsync(content, Token);

        content.Position = 0;
        await using var zip = new ZipArchive(content, ZipArchiveMode.Read);
        var names = zip.Entries.Select(static e => e.FullName).ToList();
        Assert.Equal("manifest.json", names[^1]);
        Assert.Contains("inventory.csv", names);
        Assert.Contains("inventory.json", names);
        Assert.Equal(2, names.Count(static n => n.EndsWith("/order.pdf", StringComparison.Ordinal)));
        Assert.Equal(2, names.Count(static n => n.Contains("/signatures/", StringComparison.Ordinal)));
        Assert.Equal(2, names.Count(static n => n.EndsWith("/verification.json", StringComparison.Ordinal)));

        using var manifest = JsonDocument.Parse(Read(zip, "manifest.json"));
        Assert.Equal(2, manifest.RootElement.GetProperty("documentCount").GetInt32());
        var entries = manifest.RootElement.GetProperty("entries").EnumerateArray().ToDictionary(static e => e.GetProperty("name").GetString()!, static e => e.GetProperty("sha256").GetString());
        Assert.Equal(names[..^1].Order(StringComparer.Ordinal), entries.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, digest) in entries)
        {
            Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(Read(zip, name))));
        }
    }

    [Fact]
    public async Task A_damaged_file_gives_no_whole_package()
    {
        var (id, documents) = await ExpiredAsync();
        World.Files.Stored[await KeyAsync(documents[0])] = "інший вміст"u8.ToArray();

        using var content = new MemoryStream();
        var download = (await Member(Keeper).SendAsync(new DownloadCaseArchiveQuery(id))).Ok();
        await Assert.ThrowsAsync<InvalidDataException>(() => download.WriteAsync(content, Token));

        content.Position = 0;
        Assert.Throws<InvalidDataException>(() => new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true).Entries);
    }

    [Fact]
    public async Task Only_whoever_sees_every_document_of_a_closed_case_takes_the_package()
    {
        var id = await OpenCaseAsync();
        await FileAsync(await SignedAsync(), id);
        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new DownloadCaseArchiveQuery(id))).Failure());
        await CloseAsync(id);
        var narrow = World.Person("narrow.a@example.com", "Руденко", "Роман", World.World.A, AddRole("narrow-keeper", Permissions.Documents.View, Permissions.Documents.KeepCaseFiles));

        Assert.Equal(DownloadCaseArchiveHandler.HiddenCode, (await Member(narrow).SendAsync(new DownloadCaseArchiveQuery(id))).Error?.Code);
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new DownloadCaseArchiveQuery(id))).Failure());
    }

    [Theory]
    [InlineData("01/05", "01_05")]
    [InlineData("..", "case")]
    [InlineData("a\u0000b\\c:d", "a_b_c_d")]
    [InlineData(" 01-05. ", "01-05")]
    public void A_name_in_the_package_leaves_its_folder_nowhere(string name, string expected)
        => Assert.Equal(expected, CaseArchive.SafeName(name, "case"));

    /// <summary>
    /// Reads an entry of a package.
    /// </summary>
    /// <param name="zip">The package.</param>
    /// <param name="name">The entry.</param>
    /// <returns>Its content.</returns>
    private static byte[] Read(ZipArchive zip, string name)
    {
        using var source = zip.GetEntry(name)!.Open();
        using var content = new MemoryStream();
        source.CopyTo(content);
        return content.ToArray();
    }
}
