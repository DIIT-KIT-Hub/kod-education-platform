using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NetVips;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Commands.RecordFilesSigned;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Text;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Files;

namespace ODC.UnitTests.Platform.Security;

/// <summary>
/// Uploads and input (review step 5): file contents must match their extensions, workbooks are checked before they are
/// opened, large images are refused before they are decoded, Markdown sets no attributes, U+0000 never reaches the
/// database, and the storage sweeps what interrupted writes left behind.
/// </summary>
public sealed class UploadSafetyTests
{
    /// <summary>
    /// The start of a Windows executable.
    /// </summary>
    private static readonly byte[] Executable = [(byte)'M', (byte)'Z', 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];

    /// <summary>
    /// Gets every extension a document or a chat accepts.
    /// </summary>
    public static TheoryData<string> AcceptedExtensions => [.. FileRules.DocumentTypes.Keys.Concat(FileRules.ChatFileTypes.Keys).Distinct(StringComparer.OrdinalIgnoreCase)];

    [Theory]
    [MemberData(nameof(AcceptedExtensions))]
    public void Every_accepted_extension_has_a_content_signature_that_a_renamed_executable_fails(string extension)
    {
        Assert.True(FileSignatures.IsKnown(extension));
        Assert.False(FileSignatures.Matches("file" + extension, Executable));
    }

    [Theory]
    [InlineData("a.pdf", "%PDF-1.7\n")]
    [InlineData("a.docx", "PK\u0003\u0004rest")]
    [InlineData("a.odt", "PK\u0003\u0004mimetype")]
    [InlineData("a.rtf", "{\\rtf1\\ansi")]
    [InlineData("a.txt", "Звичайний текст")]
    [InlineData("a.gif", "GIF89a....")]
    [InlineData("a.mp4", "\0\0\0\u0018ftypmp42")]
    public void Content_that_matches_its_extension_passes(string fileName, string content)
        => Assert.True(FileSignatures.Matches(fileName, Encoding.Latin1.GetBytes(content)));

    [Theory]
    [InlineData("a.pdf", "<html><script>alert(1)</script>")]
    [InlineData("a.docx", "%PDF-1.7")]
    [InlineData("a.txt", "text\0with a NUL byte")]
    [InlineData("a.exe", "MZ")]
    public void Content_that_does_not_match_its_extension_fails(string fileName, string content)
        => Assert.False(FileSignatures.Matches(fileName, Encoding.Latin1.GetBytes(content)));

    [Fact]
    public async Task The_check_of_an_upload_rewinds_it()
    {
        using var content = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 document"));

        Assert.True(await FileSignatures.MatchesAsync(content, "a.pdf", TestContext.Current.CancellationToken));
        Assert.Equal(0, content.Position);
    }

    [Fact]
    public void A_workbook_that_unpacks_into_too_much_is_refused_before_it_is_opened()
    {
        using var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var part = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal).Open();
            part.Write(new byte[4 * 1024 * 1024]);
        }

        package.Position = 0;
        var exception = Assert.Throws<InvalidDataException>(() => new UserSpreadsheet().Read(package, SpreadsheetFormat.Xlsx));

        Assert.Equal("Книга Excel розпаковується в надто великий обсяг даних.", exception.Message);
    }

    [Fact]
    public void A_sheet_with_a_cell_far_away_is_refused_instead_of_walked()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Користувачі");
        sheet.Cell(1, 1).Value = "Email";
        sheet.Cell(1, 2).Value = "Прізвище";
        sheet.Cell(1, 3).Value = "Ім'я";
        sheet.Cell(1_048_576, 16_384).Value = "x";
        using var file = new MemoryStream();
        workbook.SaveAs(file);
        file.Position = 0;

        var exception = Assert.Throws<InvalidDataException>(() => new UserSpreadsheet().Read(file, SpreadsheetFormat.Xlsx));

        Assert.StartsWith("Аркуш завеликий", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_large_image_that_is_decoded_in_full_is_refused_before_decoding()
    {
        using var processor = new VipsImageProcessor(NullLogger<VipsImageProcessor>.Instance);
        using var black = Image.Black(6000, 5000);
        var png = black.PngsaveBuffer(compression: 9);

        var result = await processor.ProcessAsync(png, MediaPurpose.Chat, null, TestContext.Current.CancellationToken);

        Assert.Null(result);
    }

    [Fact]
    public void Markdown_sets_no_attributes_and_keeps_to_the_allowed_elements()
    {
        var renderer = new MarkdigRenderer(new RichTextSanitizer());

        var html = renderer.ToHtml("# Заголовок {onclick=alert(1) #x .y}\n\n[посилання](https://example.com){onmouseover=alert(2)}\n\n~~закреслено~~\n\n![](https://evil.example/pixel.png)");

        // The attribute syntax stays as text; no element carries an attribute of it.
        Assert.DoesNotMatch("<[^>]*\\s(on\\w+|id|class)=", html);
        Assert.Contains("{onclick=alert(1) #x .y}", html, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", html, StringComparison.Ordinal);
        Assert.Contains("<h2>", html, StringComparison.Ordinal);
        Assert.Contains("<del>закреслено</del>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void U0000_is_found_in_text_contracts_lists_and_file_names()
    {
        Assert.False(NulCharacters.Contains(new LoginRequestDto("nobody@example.com", "secret", RememberMe: false), 0));
        Assert.False(NulCharacters.Contains(new RecordFilesSignedCommand(["a.pdf", "b.pdf"], SignatureFormat.CAdES, "B-B"), 0));
        Assert.True(NulCharacters.Contains("a\0b", 0));
        Assert.True(NulCharacters.Contains(new LoginRequestDto("nobody\0@example.com", "secret", RememberMe: false), 0));
        Assert.True(NulCharacters.Contains(new RecordFilesSignedCommand(["a.pdf", "b\0.pdf"], SignatureFormat.CAdES, "B-B"), 0));
        Assert.True(NulCharacters.Contains(new FormFile(Stream.Null, 0, 0, "file", "a\0.pdf"), 0));
        Assert.False(NulCharacters.Contains(42, 0));
    }

    [Fact]
    public void Temporary_files_older_than_the_grace_are_swept()
    {
        using var folder = new TemporaryFolder();
        var old = Path.Combine(folder.Path, "orgs", "a", "documents", "x.tmp");
        var fresh = Path.Combine(folder.Path, "platform", "media", "ab", "y.tmp");
        var kept = Path.Combine(folder.Path, "platform", "media", "ab", "abc");
        foreach (var path in new[] { old, fresh, kept })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }

        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(kept, DateTime.UtcNow.AddDays(-2));

        var deleted = MediaCleanupService.SweepTemporaryFiles(folder.Path, DateTimeOffset.UtcNow.AddDays(-1));

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(kept));
    }
}
