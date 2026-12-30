using System.Globalization;
using System.Net;
using System.Text;
using ClosedXML.Excel;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;
using ODC.Modules.Integrations.Exchange.Commands.MarkJobsSeen;
using ODC.Modules.Integrations.Exchange.Queries.CountUnseenJobs;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Integrations;

/// <summary>
/// Imports and exports over HTTP, done by the background work of the running application: an import is checked, confirmed
/// and saved, a repeated order answers with the first job, and an export is kept among the person's jobs and downloaded there.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ExchangeHttpTests(OdcApplication app)
{
    /// <summary>
    /// More rows than a PDF takes in the quick lane.
    /// </summary>
    private const int Rows = 2_001;

    /// <summary>
    /// The address of the imports of counterparties.
    /// </summary>
    private const string Imports = "/api/v1/imports/documents.counterparties";

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_import_is_checked_confirmed_and_saved_and_an_export_is_kept_among_the_jobs()
    {
        using var admin = await app.Accounts.AdminAsync();
        await admin.RefreshContextAsync();
        var prefix = $"Обмін-{Guid.NewGuid():N}"[..14];
        var workbook = Workbook(prefix);
        var key = Guid.NewGuid();
        var search = $"/api/v1/counterparties?search={Uri.EscapeDataString(prefix)}";

        var ordered = await OrderAsync(admin, workbook, key);
        var repeated = await OrderAsync(admin, workbook, key);
        Assert.Equal(ordered.Id, repeated.Id);

        var checkedJob = await JobFiles.WaitForAsync(admin, ordered.Id, JobState.AwaitingConfirmation);
        Assert.True(checkedJob.CanConfirm);
        Assert.NotNull(checkedJob.Report);
        Assert.Empty(checkedJob.Report.Problems);
        Assert.Equal(Rows, checkedJob.Report.Rows);
        Assert.Equal(Rows, checkedJob.Report.Created);
        Assert.False(checkedJob.Report.Applied);
        Assert.Equal(0, (await admin.GetAsync<PagedResult<CounterpartyListItemDto>>(search)).TotalCount);

        using (var confirmed = await admin.SendAsync(HttpMethod.Post, $"/api/v1/jobs/{ordered.Id}/confirmation"))
        {
            await ApiClient.ExpectAsync(confirmed, HttpStatusCode.OK);
        }

        var saved = await JobFiles.WaitForAsync(admin, ordered.Id, JobState.Succeeded);
        Assert.True(saved.Report?.Applied);
        Assert.Equal(Rows, (await admin.GetAsync<PagedResult<CounterpartyListItemDto>>(search)).TotalCount);

        // The same key once more, after the job ended: still the first job, and nothing is saved twice.
        Assert.Equal(ordered.Id, (await OrderAsync(admin, workbook, key)).Id);
        Assert.Equal(Rows, (await admin.GetAsync<PagedResult<CounterpartyListItemDto>>(search)).TotalCount);

        // The answer never holds the file, however short the list is.
        using var accepted = await admin.PostAsync("/api/v1/counterparties/exports", new CounterpartyExportRequestDto(ReportFormat.Pdf, prefix));
        await ApiClient.ExpectAsync(accepted, HttpStatusCode.Accepted);
        var job = (await accepted.Content.ReadFromJsonAsync<JobDto>(ApiClient.Json, Token))!;
        Assert.Equal((JobDirection.Export, false), (job.Direction, job.IsNew));

        var made = await JobFiles.WaitForAsync(admin, job.Id, JobState.Succeeded);
        Assert.True(made.CanDownload);

        // The menu counts it until the page showed it.
        Assert.True((await admin.GetAsync<PagedResult<JobDto>>("/api/v1/jobs")).Items.Single(j => j.Id == job.Id).IsNew);
        Assert.True((await admin.GetAsync<UnseenJobsDto>("/api/v1/jobs/unseen")).Exports >= 1);
        using (var seen = await admin.PostAsync("/api/v1/jobs/seen", new SeenJobsRequestDto([job.Id, ordered.Id])))
        {
            await ApiClient.ExpectAsync(seen, HttpStatusCode.NoContent);
        }

        Assert.False((await admin.GetAsync<PagedResult<JobDto>>("/api/v1/jobs")).Items.Single(j => j.Id == job.Id).IsNew);
        var content = await JobFiles.DownloadAsync(admin, job.Id);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(content, 0, 4), StringComparison.Ordinal);
    }

    /// <summary>
    /// A workbook of counterparties: natural persons, told apart by their names.
    /// </summary>
    /// <param name="prefix">How every name begins.</param>
    /// <returns>The file.</returns>
    private static byte[] Workbook(string prefix)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Контрагенти");
        sheet.Cell(1, 1).Value = "Вид";
        sheet.Cell(1, 2).Value = "Назва";
        for (var i = 1; i <= Rows; i++)
        {
            sheet.Cell(i + 1, 1).Value = "Фізична особа";
            sheet.Cell(i + 1, 2).Value = $"{prefix} {i.ToString("D4", CultureInfo.InvariantCulture)}";
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Orders an import with a key of the request.
    /// </summary>
    /// <param name="client">The person.</param>
    /// <param name="workbook">The file.</param>
    /// <param name="key">The key.</param>
    /// <returns>The job of the answer.</returns>
    private static async Task<JobDto> OrderAsync(ApiClient client, byte[] workbook, Guid key)
    {
        using var form = new MultipartFormDataContent { { TestFiles.Part(workbook, "application/octet-stream"), "file", "counterparties.xlsx" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, Imports) { Content = form };
        request.Headers.Add("Idempotency-Key", key.ToString());
        request.Headers.Add("X-CSRF-TOKEN", client.Context!.AntiforgeryToken);
        using var response = await client.Http.SendAsync(request, Token);
        await ApiClient.ExpectAsync(response, HttpStatusCode.Accepted);
        return (await response.Content.ReadFromJsonAsync<JobDto>(ApiClient.Json, Token))!;
    }
}
