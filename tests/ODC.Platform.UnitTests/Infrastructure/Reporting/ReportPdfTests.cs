using System.Text;
using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Platform.UnitTests.Infrastructure.Reporting;

/// <summary>
/// The PDF of the report service: what stands on its pages, how tables and records are divided between them, its structure.
/// </summary>
public sealed class ReportPdfTests
{
    [Fact]
    public async Task Every_page_has_the_head_the_foot_and_the_heading_of_the_table()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Register(200), ReportFormat.Pdf));

        Assert.InRange(pdf.Pages.Count, 5, 30);
        Assert.Equal("Кабінет організаційних документів", string.Join(' ', pdf.Head.Take(2)));
        Assert.Contains("Фонд «Приклад»", pdf.Head);
        for (var i = 0; i < pdf.Pages.Count; i++)
        {
            var page = pdf.Pages[i];
            Assert.Contains("/Hd Do", page.Content, StringComparison.Ordinal);
            Assert.Equal(["Сформовано 29.12.2026 14:05 за Києвом · Олена Коваль", $"Сторінка {i + 1} з {pdf.Pages.Count}"], page.Foot);

            // No page holds the note alone: a row stands with it, under the heading of the table.
            Assert.Contains(page.Texts, static t => t.Text.StartsWith("2026/", StringComparison.Ordinal));
            Assert.Single(page.Texts, static t => t is { Text: "Номер", IsBold: true });
        }
    }

    [Fact]
    public async Task A_register_holds_its_title_its_filters_and_every_row_once()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Register(200), ReportFormat.Pdf));

        var texts = pdf.Pages.SelectMany(static p => p.Texts).ToList();
        Assert.Equal(("Реєстр документів", 18d, true), (texts[0].Text, texts[0].Size, texts[0].IsBold));
        Assert.Contains(texts, static t => t.Text == "з 01.12.2026 до 29.12.2026");
        for (var i = 1; i <= 200; i++)
        {
            Assert.Single(texts, t => t.Text == $"2026/{i:D6}");
        }
    }

    [Fact]
    public async Task Ukrainian_letters_come_out_as_they_were_written()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(new ReportPaper("Їжак і ґанок", "Єдність, об'єднання, м’ята", [new ReportText("Щедрість №1 — «лапки» і ₴")])));

        Assert.Equal("Їжак і ґанок Єдність, об'єднання, м’ята Щедрість №1 — «лапки» і ₴", pdf.Pages[0].Text);
    }

    [Fact]
    public async Task A_character_the_font_lacks_fails_nothing_and_is_still_copied()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(new ReportPaper("Звіт", null, [new ReportText("山田 😀")])));

        Assert.Equal("Звіт 山田 😀", pdf.Pages[0].Text);
    }

    [Fact]
    public async Task A_broken_character_fails_nothing()
    {
        using var desk = new ReportDesk();
        var table = new ReportTable("Звіт \ud83d", [new ReportColumn("Назва")], [["а\ud83dб\u0001\tв"]], []);

        var pdf = new ReportPdfFile(await desk.WriteAsync(table, ReportFormat.Pdf));

        Assert.Contains("а\ufffdб в", pdf.Pages[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wide_table_turns_the_page_and_a_narrow_one_does_not()
    {
        using var desk = new ReportDesk();
        var narrow = new ReportTable("Теми", [new ReportColumn("Код", ReportColumnKind.Code), new ReportColumn("Назва")], [["1", "Освіта"]], []);

        var wide = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Register(20), ReportFormat.Pdf));
        var upright = new ReportPdfFile(await desk.WriteAsync(narrow, ReportFormat.Pdf));

        Assert.True(wide.Pages[0].Width > wide.Pages[0].Height);
        Assert.True(upright.Pages[0].Width < upright.Pages[0].Height);
    }

    [Fact]
    public async Task A_table_too_wide_for_a_page_leaves_its_last_details_out_and_names_them()
    {
        using var desk = new ReportDesk();

        var texts = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Wide(3), ReportFormat.Pdf)).Pages.SelectMany(static p => p.Texts).Select(static t => t.Text).ToList();

        // Every word and every number that is left stands whole.
        Assert.Contains("2026/000001", texts);
        Assert.Contains("29.12.2026, 14:05", texts);
        Assert.Contains(texts, static t => t.Contains("Учасники", StringComparison.Ordinal));
        Assert.DoesNotContain("Походження", texts);
        Assert.Contains("Походження. Вони є у файлах Excel і CSV.", string.Join(' ', texts), StringComparison.Ordinal);
        Assert.StartsWith("На аркуш не вмістилися стовпці:", texts.Single(static t => t.StartsWith("На аркуш", StringComparison.Ordinal)), StringComparison.Ordinal);

        var csv = Encoding.UTF8.GetString(await desk.WriteAsync(ReportSamples.Wide(3), ReportFormat.Csv));
        Assert.Contains("Походження", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("На аркуш", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_with_room_for_its_details_shows_them()
    {
        using var desk = new ReportDesk();
        var table = new ReportTable("Документи", [new ReportColumn("Номер", ReportColumnKind.Code), new ReportColumn("Теги", IsDetail: true)], [["2026/000001", "кадри"]], []);

        var texts = new ReportPdfFile(await desk.WriteAsync(table, ReportFormat.Pdf)).Pages[0].Texts.Select(static t => t.Text).ToList();

        Assert.Contains("кадри", texts);
        Assert.DoesNotContain(texts, static t => t.StartsWith("На аркуш", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Numbers_end_at_the_right_side_of_their_column()
    {
        using var desk = new ReportDesk();
        var table = new ReportTable("Суми", [new ReportColumn("Назва"), new ReportColumn("Сума", ReportColumnKind.Money)], [["а", 1m], ["б", 1234567.5m]], []);

        var pdf = new ReportPdfFile(await desk.WriteAsync(table, ReportFormat.Pdf));

        var small = Assert.Single(pdf.Pages[0].Texts, static t => t.Text == "1,00");
        var large = Assert.Single(pdf.Pages[0].Texts, static t => t.Text.EndsWith("567,50", StringComparison.Ordinal));
        Assert.True(small.Left > large.Left + 10);
    }

    [Fact]
    public async Task A_row_longer_than_a_page_and_a_word_longer_than_a_column_are_divided()
    {
        using var desk = new ReportDesk();
        var word = new string('щ', 400);
        var text = string.Join(' ', Enumerable.Range(1, 3000).Select(static n => $"слово{n}"));
        var table = new ReportTable("Довге", [new ReportColumn("Код", ReportColumnKind.Code), new ReportColumn("Текст")], [["1", text], ["2", word]], []);

        var pdf = new ReportPdfFile(await desk.WriteAsync(table, ReportFormat.Pdf));

        var all = string.Join(' ', pdf.Pages.Select(static p => p.Text));
        Assert.True(pdf.Pages.Count > 2);
        Assert.Contains("слово1 ", all, StringComparison.Ordinal);
        Assert.Contains("слово3000", all, StringComparison.Ordinal);
        Assert.Equal(word.Length, all.Count(static c => c == 'щ'));
        Assert.All(pdf.Pages.SelectMany(static p => p.Texts), static t => Assert.True(t.Bottom > 48));
    }

    [Fact]
    public async Task A_record_stays_on_one_page_and_a_heading_with_what_follows_it()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Signatures(40)));

        Assert.True(pdf.Pages.Count > 3);
        foreach (var page in pdf.Pages)
        {
            // Every record has one title and one line of time: a page with one of them has the other.
            Assert.Equal(page.Texts.Count(static t => t.Text.EndsWith("Шевченко Марія Олександрівна", StringComparison.Ordinal)), page.Texts.Count(static t => t.Text == "Час підпису"));
            Assert.False(page.Texts[^1].Text is "Підписи" or "Перевірка");
        }
    }

    [Fact]
    public async Task The_note_that_ends_a_sheet_never_takes_a_page_alone()
    {
        using var desk = new ReportDesk();

        for (var count = 1; count <= 14; count++)
        {
            var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Signatures(count)));

            Assert.Contains(pdf.Pages[^1].Texts, static t => t.Text == "Перевірка");
        }
    }

    [Fact]
    public async Task A_day_and_its_time_stay_in_one_line_while_the_texts_beside_them_have_room()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Register(20), ReportFormat.Pdf));

        Assert.Contains(pdf.Pages[0].Texts, static t => t.Text == "29.12.2026, 13:05");
    }

    [Fact]
    public async Task A_sheet_draws_its_code_its_icons_and_its_mark()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Signatures(5, "Анульовано")));

        var content = string.Concat(pdf.Pages.Select(static p => p.Content));
        Assert.Contains("АНУЛЬОВАНО", pdf.Pages[0].Text, StringComparison.Ordinal);
        Assert.Contains(" 1 re f Q", content, StringComparison.Ordinal);
        foreach (var tone in Enum.GetValues<ReportTone>())
        {
            Assert.Contains(HouseStyle.IconOf(tone).Path, content, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_file_says_what_it_is_and_what_its_parts_are()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Register(60), ReportFormat.Pdf));
        var sheet = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Signatures(5)));

        Assert.Contains($"/Title <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("Реєстр документів"))}>", pdf.Information, StringComparison.Ordinal);
        Assert.Contains($"/Author <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("Кабінет організаційних документів"))}>", pdf.Information, StringComparison.Ordinal);
        Assert.Contains("/CreationDate (D:20261229140500+02'00')", pdf.Information, StringComparison.Ordinal);
        Assert.Contains("/Lang (uk-UA)", pdf.Catalog, StringComparison.Ordinal);
        Assert.Contains("/MarkInfo << /Marked true >>", pdf.Catalog, StringComparison.Ordinal);
        Assert.DoesNotContain("pdfuaid", pdf.Catalog, StringComparison.OrdinalIgnoreCase);

        // The heading of the table is read once, however many pages repeat it.
        Assert.Equal(8, pdf.Elements("TH").Count);
        Assert.Equal(61, pdf.Elements("TR").Count);
        Assert.Equal(480, pdf.Elements("TD").Count);
        Assert.Single(pdf.Elements("H1"));
        Assert.Equal(2, sheet.Elements("H2").Count);
        Assert.Equal(5, sheet.Elements("H3").Count);
        Assert.Contains("/Alt", Assert.Single(sheet.Elements("Figure")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Everything_a_tagged_page_draws_is_a_part_or_an_artifact()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Signatures(12, "Анульовано")));

        foreach (var page in pdf.Pages)
        {
            var isOpen = false;
            foreach (var line in page.Content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.EndsWith("BDC", StringComparison.Ordinal) || line.EndsWith("BMC", StringComparison.Ordinal))
                {
                    Assert.False(isOpen);
                    isOpen = true;
                }
                else if (line == "EMC")
                {
                    Assert.True(isOpen);
                    isOpen = false;
                }
                else if (!line.EndsWith(" g", StringComparison.Ordinal) && !line.EndsWith(" G", StringComparison.Ordinal) && !line.EndsWith(" w", StringComparison.Ordinal))
                {
                    Assert.True(isOpen, line);
                }
            }

            Assert.False(isOpen);
        }
    }

    [Fact]
    public async Task A_long_register_has_no_structure_and_all_its_pages()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Register(3_000), ReportFormat.Pdf));

        Assert.DoesNotContain("StructTreeRoot", pdf.Catalog, StringComparison.Ordinal);
        Assert.Single(pdf.Pages.SelectMany(static p => p.Texts), static t => t.Text == "2026/003000");
        Assert.Equal($"Сторінка {pdf.Pages.Count} з {pdf.Pages.Count}", pdf.Pages[^1].Foot[1]);
    }

    [Fact]
    public async Task An_empty_table_says_so()
    {
        using var desk = new ReportDesk();

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Register(0), ReportFormat.Pdf));

        Assert.Contains("Записів немає.", Assert.Single(pdf.Pages).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_without_an_organization_and_a_person_names_neither()
    {
        using var desk = new ReportDesk(organization: string.Empty, person: null);

        var pdf = new ReportPdfFile(await desk.WriteAsync(ReportSamples.Signatures(1)));

        Assert.Equal(2, pdf.Head.Count);
        Assert.Equal("Сформовано 29.12.2026 14:05 за Києвом", pdf.Pages[0].Foot[0]);
    }

    [Fact]
    public async Task An_amount_longer_than_the_sampled_ones_stays_in_one_line()
    {
        using var desk = new ReportDesk();
        var table = new ReportTable(
            "Договори",
            [new ReportColumn("Номер", ReportColumnKind.Code), new ReportColumn("Назва"), new ReportColumn("Сума", ReportColumnKind.Money)],
            [.. Enumerable.Range(0, 1000).Select(static IReadOnlyList<object?> (i) => [$"{i}", "Договір", i == 333 ? 125_000_000m : i])],
            []);

        var pdf = new ReportPdfFile(await desk.WriteAsync(table, ReportFormat.Pdf));

        Assert.Contains(pdf.Pages.SelectMany(static p => p.Texts), static t => string.Concat(t.Text.Where(char.IsAsciiDigit)) == "12500000000");
    }
}
