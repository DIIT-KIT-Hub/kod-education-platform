using System.Net;
using System.Text;
using System.Text.Json;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The import of documents signed outside the cabinet over HTTP: a trial, the import, the file as it came, and nothing of it
/// for another organization or for a person without the permission.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class DocumentImportTests(OdcApplication app)
{
    /// <summary>
    /// The address of the import.
    /// </summary>
    private const string Address = "/api/v1/document-imports";

    [Fact]
    public async Task A_signed_file_is_checked_imported_and_closed_to_others()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var now = DateTimeOffset.UtcNow;
        using var key = app.Authority.Issue(TestAuthority.Person("Коваленко", "Марія Андріївна", "3000055555"), now.AddDays(-1), now.AddYears(1));
        var signed = TestAuthority.SignEnveloped(key, Encoding.UTF8.GetBytes($"Договір {Guid.NewGuid()}"), now);
        var unit = (await director.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0].Id;

        var trial = await SendAsync(director, unit, commit: false, signed);
        Assert.Equal((false, 1), (trial.IsCommitted, trial.Accepted));
        Assert.Null(Assert.Single(trial.Files).DocumentId);

        var report = await SendAsync(director, unit, commit: true, signed);
        var line = Assert.Single(report.Files);
        Assert.Equal(ImportVerdict.ValidNoTimeProof, Assert.Single(line.Signatures).Verdict);
        var address = $"/api/v1/documents/{line.DocumentId}/import";

        var import = await director.GetAsync<DocumentImportDto>(address);
        Assert.Equal(signed.Length, import.FileSize);
        using (var file = await director.GetAsync($"{address}/file"))
        {
            Assert.Equal("attachment", file.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal(signed, await file.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        }

        Assert.Equal("document_already_imported", Assert.Single((await SendAsync(director, unit, commit: true, signed)).Files).ErrorCode);

        using var fund = await app.Accounts.SignInAsync(Demo.FundHead);
        foreach (var foreign in new[] { address, $"{address}/file" })
        {
            using var answer = await fund.GetAsync(foreign);
            Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        }
    }

    [Fact]
    public async Task A_file_described_without_tags_fields_or_counterparties_is_checked()
    {
        // What the page sends for a document without a counterparty: a description of the file that names none of its lists
        // (an empty list has no part in a form). The lists then arrive as nothing at all, and the trial once failed on them.
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var now = DateTimeOffset.UtcNow;
        using var key = app.Authority.Issue(TestAuthority.Person("Коваленко", "Марія Андріївна", "3000055555"), now.AddDays(-1), now.AddYears(1));
        var signed = TestAuthority.SignEnveloped(key, Encoding.UTF8.GetBytes($"Акт {Guid.NewGuid()}"), now);
        var unit = (await director.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0].Id;

        (string Name, string Value)[][] descriptions =
        [
            [("items[0].file", "0")],
            [("items[0].file", "0"), ("items[0].title", "Акт звірки"), ("items[0].tags[0]", "звірка")],
        ];
        foreach (var description in descriptions)
        {
            using var answer = await director.SendFormAsync(HttpMethod.Post, Address, [.. Fields(unit, commit: false), .. description], File(signed));
            var text = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(answer.IsSuccessStatusCode, text);
            var report = JsonSerializer.Deserialize<ImportReportDto>(text, ApiClient.Json)!;
            Assert.Equal((false, 1), (report.IsCommitted, report.Accepted));
        }
    }

    [Fact]
    public async Task Importing_needs_its_permission()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);

        using var answer = await engineer.SendFormAsync(HttpMethod.Post, Address, Fields(Guid.NewGuid(), commit: false), File([1]));

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
    }

    /// <summary>
    /// The fields of the form.
    /// </summary>
    /// <param name="unit">The unit the documents belong to.</param>
    /// <param name="commit">Whether the documents are created.</param>
    /// <returns>The fields.</returns>
    private static (string Name, string Value)[] Fields(Guid unit, bool commit)
        => [("commit", commit ? "true" : "false"), ("organizationUnitId", unit.ToString())];

    /// <summary>
    /// A signed file of the form.
    /// </summary>
    /// <param name="content">Its content.</param>
    /// <returns>The file.</returns>
    private static UploadedFile File(byte[] content) => new("files", "contract.txt.p7s", content, "application/pkcs7-signature");

    /// <summary>
    /// Sends one signed file.
    /// </summary>
    /// <param name="client">Who sends it.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="commit">Whether the document is created.</param>
    /// <param name="content">The file.</param>
    /// <returns>The report.</returns>
    private static async Task<ImportReportDto> SendAsync(ApiClient client, Guid unit, bool commit, byte[] content)
    {
        using var answer = await client.SendFormAsync(HttpMethod.Post, Address, Fields(unit, commit), File(content));
        var text = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(answer.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize<ImportReportDto>(text, ApiClient.Json)!;
    }
}
