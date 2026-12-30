using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Platform.Infrastructure.Pdf;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Composition;

/// <summary>
/// The program that makes a PDF of a filled template: what comes of it, and that its failures leave neither a file nor a
/// process behind. A script stands for the program.
/// </summary>
public sealed class LibreOfficeConverterTests : IDisposable
{
    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets a file that begins as a .docx does, which is all the converter itself looks at.
    /// </summary>
    private static byte[] Docx => [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00];

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task The_PDF_of_the_program_is_the_answer_and_its_folder_is_gone()
    {
        var pdf = TextDocumentPdf.Write(new TextDocument("Назва", "1", null, "Організація", "<p>Текст</p>"), PdfFonts.Embedded);
        var converter = FakeConverter.Create(_folder, FakeConverter.Write(_folder.Path, pdf));

        Assert.Equal(pdf, (await converter.ToPdfAsync(Docx, Token)).Ok());

        AssertClean();
    }

    [Fact]
    public async Task What_does_not_begin_as_an_archive_never_reaches_the_program()
    {
        var pdf = TextDocumentPdf.Write(new TextDocument("Назва", "1", null, "Організація", "<p>Текст</p>"), PdfFonts.Embedded);
        var converter = FakeConverter.Create(_folder, FakeConverter.Write(_folder.Path, pdf));

        // The program here would answer with a good PDF whatever it is given.
        foreach (var content in (byte[][])[[], [0x50, 0x4B], "<html><body>text</body></html>"u8.ToArray(), [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]])
        {
            var result = await converter.ToPdfAsync(content, Token);

            Assert.Equal((LibreOfficeConverter.FailedCode, ErrorType.Unavailable), (result.Error?.Code, result.Error?.Type));
        }

        AssertClean();
    }

    [Fact]
    public async Task What_the_server_does_not_read_as_a_PDF_is_a_failure()
    {
        await AssertFailsAsync(FakeConverter.Write(_folder.Path, "<html></html>"u8.ToArray()));
        await AssertFailsAsync(FakeConverter.Write(_folder.Path, "%PDF-1.7 broken"u8.ToArray()));
    }

    [Fact]
    public async Task A_program_that_fails_writes_nothing_or_is_missing_is_a_failure()
    {
        await AssertFailsAsync(FakeConverter.Write(_folder.Path, null, exitCode: 3));
        await AssertFailsAsync(FakeConverter.Write(_folder.Path, null));
        await AssertFailsAsync(Path.Combine(_folder.Path, "missing"));
    }

    [Fact]
    public async Task A_program_that_hangs_is_stopped()
    {
        var started = TimeProvider.System.GetTimestamp();

        await AssertFailsAsync(FakeConverter.Write(_folder.Path, null, hangs: true), timeoutSeconds: 1);

        Assert.True(TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task The_probe_tells_whether_the_program_runs()
    {
        Assert.True(await FakeConverter.Create(_folder, FakeConverter.Write(_folder.Path, null)).ProbeAsync(Token));
        Assert.False(await FakeConverter.Create(_folder, FakeConverter.Write(_folder.Path, null, exitCode: 1)).ProbeAsync(Token));
        Assert.False(await FakeConverter.Create(_folder, Path.Combine(_folder.Path, "missing")).ProbeAsync(Token));
        AssertClean();
    }

    [Fact]
    public async Task A_full_lane_gives_no_turn_until_one_is_given_back()
    {
        using var lane = new ConversionLane(1, TimeSpan.FromMilliseconds(20));
        var turn = await lane.EnterAsync(Token);

        Assert.NotNull(turn);
        Assert.Null(await lane.EnterAsync(Token));
        turn.Dispose();
        using var next = await lane.EnterAsync(Token);
        Assert.NotNull(next);
        Assert.Equal((ConversionLane.ConversionBusyCode, ErrorType.Unavailable), (ConversionLane.Busy().Code, ConversionLane.Busy().Type));
    }

    /// <summary>
    /// Asserts that a command gives the one refusal of a failed conversion and leaves nothing.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="timeoutSeconds">How long it may take.</param>
    /// <returns>A task.</returns>
    private async Task AssertFailsAsync(string command, int timeoutSeconds = 30)
    {
        var result = await FakeConverter.Create(_folder, command, timeoutSeconds).ToPdfAsync(Docx, Token);

        Assert.Equal((LibreOfficeConverter.FailedCode, ErrorType.Unavailable), (result.Error?.Code, result.Error?.Type));
        AssertClean();
    }

    /// <summary>
    /// Asserts that no folder of a conversion is left.
    /// </summary>
    private void AssertClean() => Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_folder.Path, "work")));
}
