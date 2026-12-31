using System.Globalization;
using System.IO.Compression;
using ClosedXML.Excel;
using ODC.Platform.Infrastructure.Files;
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
    public async Task A_long_export_does_not_take_the_place_of_the_short_ones()
    {
        using var desk = new ReportDesk(new ReportLane(1, 0, TimeSpan.Zero));
        desk.Limits.UseLargeLane();
        using (await desk.Lane.EnterAsync(TestContext.Current.CancellationToken))
        {
            Assert.NotEmpty(await desk.WriteAsync(ReportSamples.Register(1), ReportFormat.Csv));
        }
    }

    [Theory]
    [InlineData(ReportFormat.Xlsx, "xlsx")]
    [InlineData(ReportFormat.Pdf, "pdf")]
    public async Task A_list_too_long_for_one_file_is_an_archive_of_its_parts(ReportFormat format, string extension)
    {
        using var desk = new ReportDesk(divided: new ReportFileLimits(SheetRows: 4, BookSheets: 1, PdfRows: 4));

        var file = (await desk.Writer.WriteAsync(ReportSamples.Register(10), format, "documents", TestContext.Current.CancellationToken)).Ok();

        Assert.Equal(("documents-20261229-1405.zip", "application/zip"), (file.FileName, file.ContentType));
        await using var archive = new ZipArchive(file.Content, ZipArchiveMode.Read);
        Assert.Equal(Enumerable.Range(1, 3).Select(i => $"documents-20261229-1405-{i}.{extension}"), archive.Entries.Select(static e => e.FullName));
        using var last = new MemoryStream();
        await using (var content = await archive.Entries[2].OpenAsync(TestContext.Current.CancellationToken))
        {
            await content.CopyToAsync(last, TestContext.Current.CancellationToken);
        }

        if (format == ReportFormat.Pdf)
        {
            Assert.Contains("Реєстр документів, частина 3 з 3", new ReportPdfFile(last.ToArray()).Pages[0].Text, StringComparison.Ordinal);
            return;
        }

        last.Position = 0;
        using var workbook = new XLWorkbook(last);
        Assert.Equal((3, "2026/000010"), (workbook.Worksheets.First().LastRowUsed()!.RowNumber(), workbook.Worksheets.First().Cell("A3").GetText()));
    }

    [Fact]
    public async Task A_long_list_goes_through_the_disk_and_comes_back_whole()
    {
        using var desk = new ReportDesk();
        using var rows = desk.Writer.NewRows();
        var moment = new DateTimeOffset(2026, 12, 29, 12, 5, 0, TimeSpan.Zero);
        const int Count = ReportRows.Kept + (3 * ReportRows.BlockRows) + 7;
        for (var i = 0; i < Count; i++)
        {
            rows.Add(RowOf(i));
        }

        Assert.Equal(Count, rows.Count);
        Assert.Equal((ReportRows.Kept / ReportRows.BlockRows) + 3, rows.Spooled);
        Assert.Equal(Enumerable.Range(0, Count).Select(RowOf), rows);
        Assert.Equal(RowOf(Count - 1), rows[Count - 1]);
        Assert.Equal(RowOf(3), rows[3]);
        Assert.Throws<ArgumentOutOfRangeException>(() => rows[Count]);

        rows.Clear();
        rows.Add(RowOf(1));
        Assert.Equal([RowOf(1)], rows);

        IReadOnlyList<object?> RowOf(int i) => [$"Рядок {i}", null, i, (long)i << 33, i / 100m, i / 8d, new DateOnly(2026, 1, 1).AddDays(i % 365), moment.AddMinutes(i)];
    }

    [Fact]
    public void A_full_disk_stops_a_long_list()
    {
        using var desk = new ReportDesk();
        using var rows = desk.Writer.NewRows();
        desk.Space.IsLow = true;

        Assert.Throws<StorageUnavailableException>(() =>
        {
            for (var i = 0; i < ReportRows.Kept; i++)
            {
                rows.Add([i]);
            }
        });
    }

    [Fact]
    public async Task A_large_file_is_made_on_the_disk_and_read_from_any_place()
    {
        using var desk = new ReportDesk();
        var text = new string('я', 1_000);
        var table = new ReportTable("Довга", [new ReportColumn("Номер", ReportColumnKind.Number), new ReportColumn("Текст")], [.. Enumerable.Range(1, 6_000).Select(i => new object?[] { i, text })], []);

        var file = (await desk.Writer.WriteAsync(table, ReportFormat.Csv, "long", TestContext.Current.CancellationToken)).Ok();

        await using var content = Assert.IsType<ReportContent>(file.Content);
        Assert.True(content.IsSpooled);
        Assert.True(content.Length > 12_000_000);
        content.Seek(-2_010, SeekOrigin.End);
        using var reader = new StreamReader(content);
        Assert.EndsWith("я\"\r\n", await reader.ReadToEndAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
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

    [Fact]
    public async Task Every_part_of_a_divided_PDF_has_the_same_columns()
    {
        using var desk = new ReportDesk(divided: new ReportFileLimits(PdfRows: 10));
        var table = new ReportTable(
            "Реєстр",
            [new ReportColumn("Номер", ReportColumnKind.Code), .. Enumerable.Range(1, 12).Select(static n => new ReportColumn($"Стовпець {n}", IsDetail: n > 2))],
            [.. Enumerable.Range(0, 20).Select(static IReadOnlyList<object?> (i) => [$"{i}", .. Enumerable.Repeat<object?>(i < 10 ? "так" : "високопрофесійна", 12)])],
            []);

        var file = (await desk.Writer.WriteAsync(table, ReportFormat.Pdf, "register", TestContext.Current.CancellationToken)).Ok();

        await using var archive = new ZipArchive(file.Content, ZipArchiveMode.Read);
        Assert.Equal(2, archive.Entries.Count);
        var left = new List<bool>();
        foreach (var entry in archive.Entries)
        {
            using var copy = new MemoryStream();
            await using (var content = await entry.OpenAsync(TestContext.Current.CancellationToken))
            {
                await content.CopyToAsync(copy, TestContext.Current.CancellationToken);
            }

            left.Add(new ReportPdfFile(copy.ToArray()).Pages.SelectMany(static p => p.Texts).Any(static t => t.Text.StartsWith("На аркуш", StringComparison.Ordinal)));
        }

        Assert.Equal(left[0], left[1]);
    }
}
