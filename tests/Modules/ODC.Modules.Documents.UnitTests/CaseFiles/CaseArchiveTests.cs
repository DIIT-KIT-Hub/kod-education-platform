using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Commands.TransferCaseFile;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Queries.ExportCaseArchive;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;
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

        var file = (await Member(Keeper).SendAsync(new ExportCaseArchiveQuery(id))).Ok();
        Assert.Equal(("case-2026-01-05.zip", "application/zip"), (file.FileName, file.ContentType));
        await using var content = file.Content;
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
    public async Task A_damaged_file_gives_no_package()
    {
        var (id, documents) = await ExpiredAsync();
        World.Files.Stored[await KeyAsync(documents[0])] = "інший вміст"u8.ToArray();

        Assert.Equal(ExportCaseArchiveHandler.DamagedCode, (await Member(Keeper).SendAsync(new ExportCaseArchiveQuery(id))).Error?.Code);
    }

    [Fact]
    public async Task Only_whoever_sees_every_document_of_a_closed_case_takes_the_package()
    {
        var id = await OpenCaseAsync();
        await FileAsync(await SignedAsync(), id);
        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new ExportCaseArchiveQuery(id))).Failure());
        await CloseAsync(id);
        var narrow = World.Person("narrow.a@example.com", "Руденко", "Роман", World.World.A, AddRole("narrow-keeper", Permissions.Documents.View, Permissions.Documents.KeepCaseFiles));

        Assert.Equal(CaseArchive.HiddenCode, (await Member(narrow).SendAsync(new ExportCaseArchiveQuery(id))).Error?.Code);
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new ExportCaseArchiveQuery(id))).Failure());
    }

    [Fact]
    public async Task A_large_case_is_left_to_the_large_lane_and_a_refused_one_is_never_ordered()
    {
        var (id, documents) = await ExpiredAsync();
        await World.Db.Database.ExecuteSqlAsync($"UPDATE documents SET file_size = 100000000 WHERE id = {documents[0]}", Token);
        var keeper = Member(Keeper);
        Assert.Equal(ReportLimits.TooLargeCode, (await keeper.SendAsync(new ExportCaseArchiveQuery(id))).Error?.Code);
        keeper.Get<ReportLimits>().UseLargeLane();
        await (await keeper.SendAsync(new ExportCaseArchiveQuery(id))).Ok().Content.DisposeAsync();

        var open = await OpenCaseAsync(Details("01-06"));
        var check = keeper.Get<IReportOrderCheck<ExportCaseArchiveQuery>>();
        Assert.Null(await check.CheckAsync(new ExportCaseArchiveQuery(id), Token));
        Assert.Equal(ErrorType.Validation, (await check.CheckAsync(new ExportCaseArchiveQuery(open), Token))?.Type);
        Assert.Equal(ErrorType.NotFound, (await check.CheckAsync(new ExportCaseArchiveQuery(Guid.NewGuid()), Token))?.Type);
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
