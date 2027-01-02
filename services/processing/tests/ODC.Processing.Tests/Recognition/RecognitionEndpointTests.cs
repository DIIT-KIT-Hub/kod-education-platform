using System.Diagnostics;
using System.Net;
using System.Text;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Tests.Support;

namespace ODC.Processing.Tests.Recognition;

/// <summary>
/// Scans read by the service. Scripts stand for Tesseract and Poppler, but in the last test, which needs the real ones.
/// </summary>
public sealed class RecognitionEndpointTests
{
    /// <summary>
    /// Where Debian and Ubuntu install the programs.
    /// </summary>
    private static readonly string[] RealPrograms = ["/usr/bin/tesseract", "/usr/bin/pdftoppm", "/usr/bin/pdfinfo", "/usr/bin/prlimit"];

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_page_of_a_PDF_is_drawn_and_read_and_nothing_stays_on_the_disk()
    {
        await using var service = await RunningService.StartAsync(static folder => Programs(folder, pages: 3));
        using var client = service.Allowed("odc-worker");
        using var response = await ReadyAsync(client, RunningService.Fixture("two-pages.pdf"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(RecognitionFrame.ContentType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new RecognizedText("page 1\fpage 2\fpage 3", 3, false), await ReadTextAsync(response));
        Assert.Empty(Directory.Exists(FolderOf(service)) ? Directory.GetFileSystemEntries(FolderOf(service)) : []);
    }

    [Fact]
    public async Task Pages_beyond_the_limit_are_left_out_and_the_answer_says_so()
    {
        await using var service = await RunningService.StartAsync(static folder => [.. Programs(folder, pages: 3), "--Recognition:MaxPages=2"]);
        using var client = service.Allowed();
        using var response = await ReadyAsync(client, RunningService.Fixture("two-pages.pdf"));

        // Nothing of the two pages was left out; the third is where another request goes on.
        Assert.Equal(new RecognizedText("page 1\fpage 2", 2, false, 3), await ReadTextAsync(response));
    }

    [Theory]
    [InlineData("2", "page 2\fpage 3", 0)]
    [InlineData("3", "page 3", 0)]
    [InlineData("1", "page 1\fpage 2", 3)]
    [InlineData("zero", "page 1\fpage 2", 3)]
    public async Task A_request_goes_on_from_the_page_it_names(string first, string text, int next)
    {
        await using var service = await RunningService.StartAsync(static folder => [.. Programs(folder, pages: 3), "--Recognition:MaxPages=2"]);
        using var client = service.Allowed();
        using (await ReadyAsync(client, RunningService.Fixture("two-pages.pdf")))
        {
            client.DefaultRequestHeaders.Add(ProcessingHeaders.FirstPage, first);
        }

        using var response = await ReadyAsync(client, RunningService.Fixture("two-pages.pdf"));

        Assert.Equal(new RecognizedText(text, text.Split('\f').Length, false, next), await ReadTextAsync(response));
    }

    [Fact]
    public async Task A_page_after_the_last_one_and_a_second_page_of_a_picture_are_refused()
    {
        await using var service = await RunningService.StartAsync(static folder => Programs(folder, pages: 3));
        using var client = service.Allowed();
        using (await ReadyAsync(client, RunningService.Fixture("two-pages.pdf")))
        {
            client.DefaultRequestHeaders.Add(ProcessingHeaders.FirstPage, "4");
        }

        using var beyond = await ReadyAsync(client, RunningService.Fixture("two-pages.pdf"));
        using var picture = await SendAsync(client, RunningService.Fixture("rotated.jpg"));

        AssertRefused(ProcessingOutcomes.Failed, beyond);
        AssertRefused(ProcessingOutcomes.Failed, picture);
    }

    [Theory]
    [InlineData("1", "page 1")]
    [InlineData("9", "page 1\fpage 2")]
    [InlineData("0", "page 1\fpage 2")]
    [InlineData("two", "page 1\fpage 2")]
    public async Task A_request_may_ask_for_fewer_pages_and_never_for_more(string asked, string text)
    {
        await using var service = await RunningService.StartAsync(static folder => [.. Programs(folder, pages: 3), "--Recognition:MaxPages=2"]);
        using var client = service.Allowed();
        using (await ReadyAsync(client, RunningService.Fixture("two-pages.pdf")))
        {
            client.DefaultRequestHeaders.Add(ProcessingHeaders.MaxPages, asked);
        }

        using var response = await ReadyAsync(client, RunningService.Fixture("two-pages.pdf"));

        var pages = text.Split('\f').Length;
        Assert.Equal(new RecognizedText(text, pages, false, pages + 1), await ReadTextAsync(response));
    }

    [Fact]
    public async Task An_image_is_prepared_by_the_service_and_what_is_neither_is_refused()
    {
        await using var service = await RunningService.StartAsync(static folder => Programs(folder, pages: 0));
        using var client = service.Allowed();
        using var image = await ReadyAsync(client, RunningService.Fixture("rotated.jpg"));
        using var page = await SendAsync(client, RunningService.Fixture("page.png"));
        using var oversized = await SendAsync(client, RunningService.Fixture("oversized.png"));

        // The script finds a PNG file, though a JPEG was sent.
        Assert.Equal(new RecognizedText("image", 1, false), await ReadTextAsync(image));
        AssertRefused(ProcessingOutcomes.NotAnImage, page);
        AssertRefused(ProcessingOutcomes.TooComplex, oversized);
    }

    [Fact]
    public async Task A_PDF_that_cannot_be_opened_and_one_no_page_of_which_is_read_are_refused()
    {
        await using var service = await RunningService.StartAsync(static folder => Programs(folder, pages: 0));
        using var client = service.Allowed();
        using var empty = await ReadyAsync(client, RunningService.Fixture("two-pages.pdf"));

        await using var broken = await RunningService.StartAsync(static folder => Programs(folder, pages: null));
        using var other = broken.Allowed();
        using var unreadable = await ReadyAsync(other, RunningService.Fixture("two-pages.pdf"));

        AssertRefused(ProcessingOutcomes.Failed, empty);
        AssertRefused(ProcessingOutcomes.NotAnImage, unreadable);
    }

    [Fact]
    public async Task Without_the_programs_or_a_language_the_scan_may_be_sent_later()
    {
        await using var without = await RunningService.StartAsync();
        await using var unknown = await RunningService.StartAsync(static folder => [.. Programs(folder, pages: 1), "--Recognition:Languages=ukr+deu"]);
        using var first = without.Allowed();
        using var second = unknown.Allowed();

        foreach (var client in (HttpClient[])[first, second])
        {
            using var response = await SendAsync(client, RunningService.Fixture("two-pages.pdf"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(ProcessingOutcomes.Busy, RunningService.OutcomeOf(response));
            Assert.NotNull(response.Headers.RetryAfter);
        }
    }

    [Fact]
    public async Task The_real_programs_read_the_words_of_a_PDF_within_their_limits()
    {
        if (RealPrograms.FirstOrDefault(static p => !File.Exists(p)) is { } missing)
        {
            // On the build server a missing program is a mistake of its setup, not a reason to skip.
            Assert.False(Environment.GetEnvironmentVariable("CI") == "true", $"{missing} is not installed.");
            Assert.Skip($"{missing} is not installed.");
        }

        await using var service = await RunningService.StartAsync(static _ =>
        [
            $"--Recognition:Command={RealPrograms[0]}",
            $"--Recognition:RasterizerCommand={RealPrograms[1]}",
            $"--Recognition:PageCountCommand={RealPrograms[2]}",
            $"--Recognition:LimiterCommand={RealPrograms[3]}",
        ]);
        using var client = service.Allowed();
        using var response = await ReadyAsync(client, RunningService.Fixture("two-pages.pdf"));

        var text = await ReadTextAsync(response);
        Assert.NotNull(text);
        Assert.Equal((2, false), (text.Pages, text.IsTruncated));
        var pages = text.Text.Split('\f');
        Assert.Contains("holiday", pages[0], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("second", pages[1], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_real_programs_read_a_page_photographed_in_uneven_light()
    {
        if (RealPrograms.FirstOrDefault(static p => !File.Exists(p)) is { } missing)
        {
            Assert.False(Environment.GetEnvironmentVariable("CI") == "true", $"{missing} is not installed.");
            Assert.Skip($"{missing} is not installed.");
        }

        await using var service = await RunningService.StartAsync(static _ =>
        [
            $"--Recognition:Command={RealPrograms[0]}",
            $"--Recognition:RasterizerCommand={RealPrograms[1]}",
            $"--Recognition:PageCountCommand={RealPrograms[2]}",
            $"--Recognition:LimiterCommand={RealPrograms[3]}",
        ]);
        using var client = service.Allowed();

        // A made-up order on a sheet photographed askew, in uneven light, with the grain of a camera (tools/ScanAccuracy
        // makes it): with one level of grey for the whole page Tesseract read one of these words, with the level of each
        // place it reads them all.
        using var response = await ReadyAsync(client, RunningService.Fixture("photographed-page.jpg"));

        var text = await ReadTextAsync(response);
        Assert.NotNull(text);
        foreach (var word in (string[])["НАКАЗУЮ", "графік", "відпусток", "підрозділів", "бухгалтеру", "Контроль"])
        {
            Assert.Contains(word, text.Text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Asserts a refusal for good.
    /// </summary>
    /// <param name="outcome">Its reason.</param>
    /// <param name="response">The answer.</param>
    private static void AssertRefused(string outcome, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(outcome, RunningService.OutcomeOf(response));
    }

    /// <summary>
    /// Sends a scan as soon as the service has asked its programs whether they are there.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="scan">The scan.</param>
    /// <returns>The first answer that is not "later".</returns>
    private static async Task<HttpResponseMessage> ReadyAsync(HttpClient client, byte[] scan)
    {
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            var response = await SendAsync(client, scan);
            if (response.StatusCode != HttpStatusCode.ServiceUnavailable || Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(30))
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(100, Token);
        }
    }

    /// <summary>
    /// Sends a scan.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="scan">The scan.</param>
    /// <returns>The answer.</returns>
    private static Task<HttpResponseMessage> SendAsync(HttpClient client, byte[] scan)
        => client.PostAsync(new Uri(ProcessingRoutes.Recognitions, UriKind.Relative), new ByteArrayContent(scan), Token);

    /// <summary>
    /// Reads the words of an answer.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The words.</returns>
    private static async Task<RecognizedText?> ReadTextAsync(HttpResponseMessage response) => RecognitionFrame.Read(await response.Content.ReadAsByteArrayAsync(Token));

    /// <summary>
    /// The folder of the recognitions of a service.
    /// </summary>
    /// <param name="service">The service.</param>
    /// <returns>Its path.</returns>
    private static string FolderOf(RunningService service) => Path.Combine(Path.GetDirectoryName(service.WorkFolder)!, "odc-recognition");

    /// <summary>
    /// Writes programs that take the arguments of the real ones: a page is drawn as its number, and what was drawn is what is
    /// read.
    /// </summary>
    /// <param name="folder">Where they go.</param>
    /// <param name="pages">How many pages every PDF has; <see langword="null"/>: none can be opened.</param>
    /// <returns>The settings that name them.</returns>
    private static IEnumerable<string> Programs(string folder, int? pages)
    {
        // The title of the file comes first and lies about the pages.
        var count = Script(
            folder,
            "pdfinfo",
            pages is null ? "exit /b 1" : $"echo Pages:          900\r\necho Pages:          {pages}",
            pages is null ? "exit 1" : $"echo 'Pages:          900'\necho 'Pages:          {pages}'");
        var draw = Script(
            folder,
            "pdftoppm",
            "set page=%~2\r\n:next\r\nif \"%~1\"==\"\" goto done\r\nset out=%~1\r\nshift\r\ngoto next\r\n:done\r\n>\"%out%.pgm\" echo page %page%",
            "page=$2\nfor out in \"$@\"; do :; done\necho \"page $page\" > \"$out.pgm\"");
        var read = Script(
            folder,
            "tesseract",
            "if \"%~1\"==\"--list-langs\" goto langs\r\nif \"%~x1\"==\".png\" goto image\r\ncopy /b \"%~1\" \"%~2.txt\" >nul\r\nexit /b 0\r\n:image\r\n>\"%~2.txt\" echo image\r\nexit /b 0\r\n:langs\r\necho List of available languages (3):\r\necho eng\r\necho osd\r\necho ukr",
            "case \"$1\" in\n--list-langs) printf 'List of available languages (3):\\neng\\nosd\\nukr\\n' ;;\n*.png) echo image > \"$2.txt\" ;;\n*) cp \"$1\" \"$2.txt\" ;;\nesac");
        return
        [
            $"--Recognition:Command={read}",
            $"--Recognition:RasterizerCommand={draw}",
            $"--Recognition:PageCountCommand={count}",
        ];
    }

    /// <summary>
    /// Writes a program.
    /// </summary>
    /// <param name="folder">Where it goes.</param>
    /// <param name="name">Its name.</param>
    /// <param name="batch">What it does on Windows.</param>
    /// <param name="shell">What it does elsewhere.</param>
    /// <returns>Its path.</returns>
    private static string Script(string folder, string name, string batch, string shell)
    {
        if (OperatingSystem.IsWindows())
        {
            var command = Path.Combine(folder, $"{name}.cmd");
            File.WriteAllText(command, $"@echo off\r\n{batch}\r\n", Encoding.ASCII);
            return command;
        }

        var script = Path.Combine(folder, $"{name}.sh");
        File.WriteAllText(script, $"#!/bin/sh\n{shell}\n", Encoding.ASCII);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return script;
    }
}
