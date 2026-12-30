using System.Globalization;
using ODC.Platform.Infrastructure.Reporting;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Reporting;

/// <summary>
/// The report service itself: the names of the files, the lane, the refusals, the language, the same bytes for the same report.
/// </summary>
public sealed class ReportWriterTests
{
    [Theory]
    [InlineData(ReportFormat.Xlsx, "documents-20261229-1405.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData(ReportFormat.Csv, "documents-20261229-1405.csv", "text/csv; charset=utf-8")]
    [InlineData(ReportFormat.Pdf, "documents-20261229-1405.pdf", "application/pdf")]
    public async Task A_list_is_named_by_its_moment(ReportFormat format, string name, string contentType)
    {
        using var desk = new ReportDesk();

        var file = (await desk.Writer.WriteAsync(ReportSamples.Register(1), format, "documents", TestContext.Current.CancellationToken)).Ok();

        await using var content = file.Content;
        Assert.Equal((name, contentType, 0L), (file.FileName, file.ContentType, content.Position));
        Assert.True(content.Length > 0);
    }

    [Fact]
    public async Task A_sheet_and_a_template_have_their_names_alone()
    {
        using var desk = new ReportDesk();

        var sheet = (await desk.Writer.WriteAsync(ReportSamples.Signatures(1), "signatures", TestContext.Current.CancellationToken)).Ok();
        var template = (await desk.Writer.WriteAsync(ReportSamples.Template(), ReportFormat.Xlsx, "users-template", TestContext.Current.CancellationToken)).Ok();

        Assert.Equal(("signatures.pdf", "users-template.xlsx"), (sheet.FileName, template.FileName));
        await sheet.Content.DisposeAsync();
        await template.Content.DisposeAsync();
    }

    [Theory]
    [InlineData(ReportFormat.Xlsx)]
    [InlineData(ReportFormat.Csv)]
    [InlineData(ReportFormat.Pdf)]
    public async Task The_same_report_has_the_same_bytes(ReportFormat format)
    {
        using var first = new ReportDesk();
        using var second = new ReportDesk();

        Assert.Equal(await first.WriteAsync(ReportSamples.Register(50), format), await second.WriteAsync(ReportSamples.Register(50), format));
    }

    [Fact]
    public async Task The_same_sheet_has_the_same_bytes()
    {
        using var desk = new ReportDesk();

        Assert.Equal(await desk.WriteAsync(ReportSamples.Signatures(5)), await desk.WriteAsync(ReportSamples.Signatures(5)));
    }

    [Fact]
    public async Task A_busy_server_refuses_for_now_and_serves_again()
    {
        using var desk = new ReportDesk(new ReportLane(1, 1, TimeSpan.Zero));
        using (await desk.Lane.EnterAsync(TestContext.Current.CancellationToken))
        {
            var refused = await desk.Writer.WriteAsync(ReportSamples.Register(1), ReportFormat.Csv, "documents", TestContext.Current.CancellationToken);

            Assert.Equal(("report_busy", ErrorType.Unavailable), (refused.Error!.Code, refused.Error.Type));
            Assert.NotNull(refused.Error.RetryAfter);
        }

        Assert.NotEmpty(await desk.WriteAsync(ReportSamples.Register(1), ReportFormat.Csv));
    }

    [Fact]
    public async Task A_pdf_of_too_many_pages_advises_excel_and_gives_its_turn_back()
    {
        using var desk = new ReportDesk(new ReportLane(1, 0, TimeSpan.Zero));

        // Each line of the text takes a line of the page, which has fewer than 75 of them: 2 000 pages hold less than this.
        var text = string.Concat(Enumerable.Repeat("я\n", 150_000));
        var refused = await desk.Writer.WriteAsync(
            new ReportTable("Довга", [new ReportColumn("Текст")], [[text]], []),
            ReportFormat.Pdf,
            "long",
            TestContext.Current.CancellationToken);

        Assert.Equal((ReportLimits.TooLargeCode, ErrorType.Validation), (refused.Error!.Code, refused.Error.Type));
        Assert.Contains("Excel", refused.Error.Message, StringComparison.Ordinal);
        Assert.NotEmpty(await desk.WriteAsync(ReportSamples.Register(1), ReportFormat.Pdf));
    }

    [Fact]
    public async Task A_cancelled_request_stops_the_writing()
    {
        using var desk = new ReportDesk();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => desk.Writer.WriteAsync(ReportSamples.Register(10), ReportFormat.Pdf, "documents", stop.Token));
    }

    [Fact]
    public async Task The_language_of_the_reader_decides()
    {
        var before = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        using var desk = new ReportDesk();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-GB");

            var pdf = new ReportPdfFile(await desk.WriteAsync(new ReportPaper("Signature sheet", null, [])));

            Assert.Contains("/Lang (en-GB)", pdf.Catalog, StringComparison.Ordinal);
            Assert.Equal(["Generated on 29 Dec 2026 14:05 Kyiv time · Олена Коваль", "Page 1 of 1"], pdf.Pages[0].Foot);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = before;
        }
    }

    [Fact]
    public async Task The_log_names_neither_the_file_nor_the_person()
    {
        using var desk = new ReportDesk();

        await desk.WriteAsync(ReportSamples.Register(3), ReportFormat.Csv);

        var line = Assert.Single(desk.Log.Messages);
        Assert.Contains("csv: 3 rows", line, StringComparison.Ordinal);
        Assert.DoesNotContain("Олена", line, StringComparison.Ordinal);
        Assert.DoesNotContain("register", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Samples_are_written_for_a_look_when_a_folder_is_named()
    {
        var folder = Environment.GetEnvironmentVariable("ODC_REPORT_SAMPLES") ?? string.Empty;
        Assert.SkipWhen(folder.Length == 0, "ODC_REPORT_SAMPLES names no folder.");
        Directory.CreateDirectory(folder);
        using var desk = new ReportDesk();

        await SaveAsync("register.pdf", await desk.WriteAsync(ReportSamples.Register(60), ReportFormat.Pdf));
        await SaveAsync("wide.pdf", await desk.WriteAsync(ReportSamples.Wide(12), ReportFormat.Pdf));
        await SaveAsync("register.xlsx", await desk.WriteAsync(ReportSamples.Register(60), ReportFormat.Xlsx));
        await SaveAsync("register.csv", await desk.WriteAsync(ReportSamples.Register(60), ReportFormat.Csv));
        await SaveAsync("signatures.pdf", await desk.WriteAsync(ReportSamples.Signatures(5)));
        await SaveAsync("signatures-annulled.pdf", await desk.WriteAsync(ReportSamples.Signatures(5, "Анульовано")));
        await SaveAsync("template.xlsx", await desk.WriteAsync(ReportSamples.Template(), ReportFormat.Xlsx));

        Task SaveAsync(string name, byte[] content) => File.WriteAllBytesAsync(Path.Combine(folder, name), content, TestContext.Current.CancellationToken);
    }
}
