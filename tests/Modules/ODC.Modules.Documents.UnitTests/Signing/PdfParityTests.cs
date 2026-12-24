using System.Text.Json;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The signed PDFs both readers must decide alike (review R6-Y01): <c>tests/fixtures/pdf-parity</c>, written by the
/// client's <c>src/test/pdfParity.ts</c> (<c>ODC_UPDATE_PDF_PARITY=1 pnpm vitest run
/// src/shared/signing/pdfParity.test.ts</c>), whose <c>manifest.json</c> names for each file the client's verdict and the
/// error the server answers. Here every file goes through the server's check of a signed PDF
/// (<see cref="PdfInspection"/>: the signature's update, then its long-term data) and its answer
/// (<see cref="DocumentSignatureVerifier.PdfRefusal"/>); the client's <c>pdfParity.test.ts</c> reads the same files.
/// </summary>
public sealed class PdfParityTests
{
    /// <summary>
    /// Gets the names of the manifest's files.
    /// </summary>
    public static TheoryData<string> Files => [.. Manifest().Select(static entry => entry.GetProperty("file").GetString()!)];

    [Fact]
    public void The_manifest_names_every_file_of_the_folder_and_each_case_once()
    {
        var named = Manifest().Select(static entry => entry.GetProperty("file").GetString()!).ToList();
        Assert.NotEmpty(named);
        Assert.Equal(named.Count, named.Distinct(StringComparer.Ordinal).Count());
        var present = Directory.EnumerateFiles(Folder(), "*.pdf").Select(Path.GetFileName).Order(StringComparer.Ordinal);
        Assert.Equal(named.Order(StringComparer.Ordinal), present);

        // The cases the review asked for are there (R6-Y01 with its control, R6-Y02, R6-Y03, R7-Y05,
        // R6-Z01, R6-A01 and R6-A02: the structures known to send pdf.js to rebuild the cross-reference, R6-A03 and
        // R6-B01: the rules no file held, and R6-B03: the tokens pdf.js reads ahead).
        foreach (var review in (string[])["R6-Y01", "R6-Y02", "R6-Y03", "R6-Z01", "R6-A01", "R6-A02", "R6-A03", "R6-B01", "R6-B03", "R7-Y05"])
        {
            Assert.Contains(Manifest(), entry => entry.GetProperty("review").GetString() == review);
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void The_server_decides_each_file_as_the_manifest_says(string file)
    {
        var entry = Manifest().Single(entry => entry.GetProperty("file").GetString() == file);
        var pdf = File.ReadAllBytes(Path.Combine(Folder(), file));
        var range = entry.GetProperty("range").EnumerateArray().Select(static value => value.GetInt32()).ToArray();
        using var inspection = new PdfInspection(PdfLimits.Default);

        var (verdict, part, _, _) = inspection.Check(pdf, entry.GetProperty("basisLength").GetInt32(), new PdfByteRange(range[0], range[1], range[2]));

        var expected = entry.GetProperty("server").ValueKind == JsonValueKind.Null ? null : entry.GetProperty("server").GetString();
        Assert.Equal(expected, DocumentSignatureVerifier.PdfRefusal(verdict, part)?.Code);

        // The client's verdict says the same: accepted exactly when it reads the file as signed to its end.
        Assert.Equal(expected is null, entry.GetProperty("client").GetString() == "signed");
    }

    /// <summary>
    /// The folder of the fixtures.
    /// </summary>
    /// <returns>The path.</returns>
    private static string Folder() => Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "fixtures", "pdf-parity");

    /// <summary>
    /// Reads the cases of the manifest.
    /// </summary>
    /// <returns>The entries.</returns>
    private static List<JsonElement> Manifest()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder(), "manifest.json")));
        return [.. manifest.RootElement.GetProperty("cases").EnumerateArray().Select(static entry => entry.Clone())];
    }
}
