using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ODC.Processing.Core.Conversion;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Lanes;
using ODC.Processing.Core.Programs;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Options;

namespace ODC.Processing.Recognition;

/// <summary>
/// Reads the words of scans with Tesseract, one scan at a time and one page after another, so the memory is that of one
/// page. A page of a PDF is first drawn by Poppler, an image first decoded by libvips: Tesseract opens nothing but pixels
/// made here. Every program runs without a shell, with a home, a time and a size of its own (<see cref="ProgramRunner"/>).
/// </summary>
internal sealed partial class ScanRecognizer : IDisposable
{
    /// <summary>
    /// The pixels of the longer side of a page: 300 dots per inch of an A4 sheet. Any page is drawn to it, whatever size it
    /// claims, so a page never takes more than 12 million pixels.
    /// </summary>
    private const int LongestSide = 3508;

    /// <summary>
    /// The largest picture of a page: a byte for each of its pixels, and some room.
    /// </summary>
    private const long MaxPictureBytes = 16L * 1024 * 1024;

    /// <summary>
    /// The largest text of a page.
    /// </summary>
    private const long MaxPageTextBytes = 4L * 1024 * 1024;

    /// <summary>
    /// How much of what a program prints is read.
    /// </summary>
    private const int KeptOutput = 64 * 1024;

    /// <summary>
    /// How far into a file the header of a PDF may stand, as viewers and the cabinet accept it.
    /// </summary>
    private const int PdfHeaderWithin = 1024;

    /// <summary>
    /// How long a scan waits for its turn.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How long one program may take for one page: a page built to take forever is left out, and the others are read.
    /// </summary>
    private static readonly TimeSpan LongestPage = TimeSpan.FromSeconds(45);

    /// <summary>
    /// The settings.
    /// </summary>
    private readonly RecognitionOptions _options;

    /// <summary>
    /// The lane.
    /// </summary>
    private readonly WorkLane _lane;

    /// <summary>
    /// The folder of the runs.
    /// </summary>
    private readonly string _folder;

    /// <summary>
    /// The folder of each run.
    /// </summary>
    private readonly RunFolders _runs;

    /// <summary>
    /// The variables of Tesseract.
    /// </summary>
    private readonly Dictionary<string, string> _variables;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<ScanRecognizer> _logger;

    /// <summary>
    /// Whether the programs answered.
    /// </summary>
    private volatile bool _isReady;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScanRecognizer"/> class.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="environment">Where the service lives.</param>
    /// <param name="logger">The logger.</param>
    public ScanRecognizer(RecognitionOptions options, IHostEnvironment environment, ILogger<ScanRecognizer> logger)
    {
        _options = options;
        _logger = logger;

        // Not the folder of the conversions: each of the two empties its own at the start.
        _folder = Path.Combine(Path.GetFullPath(options.WorkFolder, environment.ContentRootPath), "odc-recognition");
        _runs = new RunFolders(_folder, LogNotDeleted);
        _lane = new WorkLane(places: 1, options.Waiting, LongestWait);

        // One thread: the time of a page is the program's own, and the processors stay with the images and the conversions.
        _variables = new Dictionary<string, string> { ["OMP_THREAD_LIMIT"] = "1" };
        if (!string.IsNullOrWhiteSpace(options.DataFolder))
        {
            _variables["TESSDATA_PREFIX"] = options.DataFolder;
        }
    }

    /// <summary>
    /// Gets a value indicating whether every program is named.
    /// </summary>
    public bool IsConfigured => _options.IsConfigured;

    /// <summary>
    /// Reads the words of a scan, or of a part of it: the pages from the one named, as many as one request may read in its
    /// time. The answer says where another request goes on.
    /// </summary>
    /// <param name="upload">A PDF or an image, read once it has its turn.</param>
    /// <param name="firstPage">The page to begin with, from 1.</param>
    /// <param name="maxPages">How many pages are enough; never more than the service's own limit of one request.</param>
    /// <param name="cancellationToken">Stops the programs.</param>
    /// <returns>How it went.</returns>
    public async Task<ScanOutcome> ReadAsync(Stream upload, int firstPage, int maxPages, CancellationToken cancellationToken)
    {
        // A missing program is the service's trouble, never the scan's: whoever asks comes back later.
        using var turn = _isReady ? await _lane.EnterAsync(cancellationToken) : null;
        if (turn is null)
        {
            return new ScanOutcome(ScanVerdict.Busy);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        string? folder = null;
        try
        {
            folder = _runs.Create();
            var input = Path.Combine(folder, "upload");
            await using (var file = new FileStream(input, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await upload.CopyToAsync(file, limit.Token);
            }

            if (await IsPdfAsync(input, limit.Token))
            {
                return await ReadPdfAsync(input, folder, firstPage, Math.Min(maxPages, _options.MaxPages), limit.Token, cancellationToken);
            }

            // A picture is one page.
            return firstPage == 1 ? await ReadImageAsync(input, folder, limit.Token) : new ScanOutcome(ScanVerdict.Failed);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ScanOutcome(ScanVerdict.TooComplex);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            // A full folder, a program that is gone, or a client that went away in the middle of its upload.
            cancellationToken.ThrowIfCancellationRequested();
            LogNotRun(exception);
            return new ScanOutcome(ScanVerdict.Busy);
        }
        finally
        {
            if (folder is not null)
            {
                await _runs.DeleteAsync(folder);
            }
        }
    }

    /// <summary>
    /// Empties the folder of what a stopped service left: every file there is an earlier run's.
    /// </summary>
    public void Clean()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Asks whether the programs are there and Tesseract knows every language; scans are read from then on.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they are.</returns>
    public async Task<bool> ProbeAsync(CancellationToken cancellationToken)
    {
        string? folder = null;
        try
        {
            folder = _runs.Create();
            var outcome = await RunAsync(_options.Command, ["--list-langs"], folder, null, MaxPageTextBytes, cancellationToken);
            ReportTesseract(outcome);
            var known = outcome.Output.Split('\n', StringSplitOptions.TrimEntries);
            _isReady = outcome.Verdict == ConversionVerdict.Done
                && _options.Languages.Split('+').All(language => known.Contains(language, StringComparer.Ordinal))
                && IsThere(_options.RasterizerCommand)
                && IsThere(_options.PageCountCommand);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            LogNotRun(exception);
        }
        finally
        {
            if (folder is not null)
            {
                await _runs.DeleteAsync(folder);
            }
        }

        return _isReady;
    }

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

    /// <summary>
    /// Whether a program is where its path says; one named without a path is looked for by the system.
    /// </summary>
    /// <param name="command">The program.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsThere(string command) => !Path.IsPathRooted(command) || File.Exists(command);

    /// <summary>
    /// Whether an upload is a PDF. One that begins as an image is an image, whatever stands in it.
    /// </summary>
    /// <param name="path">The upload.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it is.</returns>
    private static async Task<bool> IsPdfAsync(string path, CancellationToken cancellationToken)
    {
        var start = new byte[PdfHeaderWithin];
        await using var file = File.OpenRead(path);
        var read = await file.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken);
        return IsPdf(start.AsSpan(0, read));
    }

    /// <summary>
    /// Whether the beginning of a file is that of a PDF.
    /// </summary>
    /// <param name="start">The beginning.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsPdf(ReadOnlySpan<byte> start)
        => !start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) && !start.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) && start.IndexOf("%PDF-"u8) >= 0;

    /// <summary>
    /// The line of <c>pdfinfo</c> with the number of pages.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^Pages:\s+(?<pages>\d{1,9})\s*$", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PagesLine();

    /// <summary>
    /// Whether a program that ended well wrote a file of an acceptable size.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="maxBytes">The largest size.</param>
    /// <returns><see cref="ConversionVerdict.Done"/> or <see cref="ConversionVerdict.NoResult"/>.</returns>
    private static ConversionVerdict Check(string path, long maxBytes)
        => new FileInfo(path) is { Exists: true, Length: > 0 } file && file.Length <= maxBytes ? ConversionVerdict.Done : ConversionVerdict.NoResult;

    /// <summary>
    /// The outcome of a scan whose pages were gone through.
    /// </summary>
    /// <param name="pages">What was read.</param>
    /// <param name="isTooSlow">Whether a page took longer than it may.</param>
    /// <param name="nextPage">The page another request goes on with, or 0 when the scan has none left.</param>
    /// <returns>The outcome.</returns>
    private static ScanOutcome Conclude(PageTexts pages, bool isTooSlow, int nextPage)
    {
        // Pages none of which could be read are still an answer while others follow them: the next request goes on there.
        if (pages.Pages > 0 || nextPage > 0)
        {
            return new ScanOutcome(ScanVerdict.Read, pages.Finish(nextPage));
        }

        return new ScanOutcome(isTooSlow ? ScanVerdict.TooComplex : ScanVerdict.Failed);
    }

    /// <summary>
    /// Reads an image.
    /// </summary>
    /// <param name="input">The upload.</param>
    /// <param name="folder">The folder of the run.</param>
    /// <param name="limit">Ends with the time of the scan.</param>
    /// <returns>How it went.</returns>
    private async Task<ScanOutcome> ReadImageAsync(string input, string folder, CancellationToken limit)
    {
        var picture = Path.Combine(folder, "page.png");
        var data = await File.ReadAllBytesAsync(input, limit);
        var verdict = await Task.Run(() => ScanImage.Write(data, picture, LongestSide), limit);
        if (verdict != ImageVerdict.Encoded)
        {
            return new ScanOutcome(verdict == ImageVerdict.TooManyPixels ? ScanVerdict.TooComplex : ScanVerdict.NotReadable);
        }

        var pages = new PageTexts(ProcessingLimits.MaxRecognizedBytes);
        var ended = await ReadPageAsync(picture, folder, pages, limit);
        return Conclude(pages, isTooSlow: ended == ConversionVerdict.TimedOut, nextPage: 0);
    }

    /// <summary>
    /// Reads the pages of a PDF from the one named. When the time of the request is over, what was read by then is the
    /// answer, and the page under way is where the next request begins.
    /// </summary>
    /// <param name="input">The upload.</param>
    /// <param name="folder">The folder of the run.</param>
    /// <param name="firstPage">The page to begin with.</param>
    /// <param name="maxPages">How many pages are read at most.</param>
    /// <param name="limit">Ends with the time of the scan or with the request.</param>
    /// <param name="cancellationToken">Ends with the request.</param>
    /// <returns>How it went.</returns>
    private async Task<ScanOutcome> ReadPdfAsync(string input, string folder, int firstPage, int maxPages, CancellationToken limit, CancellationToken cancellationToken)
    {
        var info = await RunAsync(_options.PageCountCommand, [input], folder, null, MaxPageTextBytes, limit);
        if (info.Verdict != ConversionVerdict.Done)
        {
            ReportPoppler(info);
            return new ScanOutcome(info.Verdict == ConversionVerdict.TimedOut ? ScanVerdict.TooComplex : ScanVerdict.NotReadable);
        }

        // The last such line is the program's own: the title of the file, which stands before it, may hold another.
        if (PagesLine().Matches(info.Output) is not [.., var line])
        {
            return new ScanOutcome(ScanVerdict.NotReadable);
        }

        var count = int.Parse(line.Groups["pages"].ValueSpan, CultureInfo.InvariantCulture);
        if (firstPage > count)
        {
            return new ScanOutcome(ScanVerdict.Failed);
        }

        var last = (int)Math.Min(count, (long)firstPage + maxPages - 1);
        var pages = new PageTexts(ProcessingLimits.MaxRecognizedBytes);
        var isTooSlow = false;
        var page = firstPage;
        try
        {
            for (; page <= last && !pages.IsFull; page++)
            {
                var ended = await DrawAsync(input, page, folder, limit);
                if (ended == ConversionVerdict.Done)
                {
                    ended = await ReadPageAsync(Path.Combine(folder, "page.pgm"), folder, pages, limit);
                }

                pages.IsCut |= ended != ConversionVerdict.Done;
                isTooSlow |= ended == ConversionVerdict.TimedOut;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && page > firstPage)
        {
            // The time of one request is over. Nothing is lost: the page under way is the one the next request begins with.
        }

        return Conclude(pages, isTooSlow, page <= count ? page : 0);
    }

    /// <summary>
    /// Draws a page of a PDF in grey.
    /// </summary>
    /// <param name="input">The PDF.</param>
    /// <param name="page">Its number.</param>
    /// <param name="folder">The folder of the run, where <c>page.pgm</c> is written.</param>
    /// <param name="limit">Ends with the time of the scan.</param>
    /// <returns>How it ended.</returns>
    private async Task<ConversionVerdict> DrawAsync(string input, int page, string folder, CancellationToken limit)
    {
        var number = page.ToString(CultureInfo.InvariantCulture);
        var picture = Path.Combine(folder, "page.pgm");
        File.Delete(picture);
        string[] arguments = ["-f", number, "-l", number, "-singlefile", "-gray", "-scale-to", LongestSide.ToString(CultureInfo.InvariantCulture), input, Path.Combine(folder, "page")];
        var outcome = await RunAsync(_options.RasterizerCommand, arguments, folder, picture, MaxPictureBytes, limit);
        ReportPoppler(outcome);
        return outcome.Verdict == ConversionVerdict.Done ? Check(picture, MaxPictureBytes) : outcome.Verdict;
    }

    /// <summary>
    /// Reads the words of a picture.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <param name="folder">The folder of the run.</param>
    /// <param name="pages">Where the words go.</param>
    /// <param name="limit">Ends with the time of the scan.</param>
    /// <returns>How it ended.</returns>
    private async Task<ConversionVerdict> ReadPageAsync(string picture, string folder, PageTexts pages, CancellationToken limit)
    {
        // The program adds ".txt" to the name itself. Mode 1 finds how the page lies: a sheet scanned sideways is read too.
        // Thresholding 2 (Sauvola) tells ink from paper by what lies around each place, not by one level for the whole page:
        // of a page photographed in uneven light the usual one read a fifth of the words, this one nearly all, and a flat
        // scan is read as before (docs/reviews/2027-01-02-scan-recognition-accuracy.md).
        var target = Path.Combine(folder, "text");
        var written = target + ".txt";
        File.Delete(written);
        var outcome = await RunAsync(_options.Command, [picture, target, "-l", _options.Languages, "--psm", "1", "--dpi", "300", "-c", "thresholding_method=2"], folder, written, MaxPageTextBytes, limit);
        ReportTesseract(outcome);
        if (outcome.Verdict != ConversionVerdict.Done)
        {
            return outcome.Verdict;
        }

        // An empty page is a page without words.
        var file = new FileInfo(written);
        if (!file.Exists || file.Length > MaxPageTextBytes)
        {
            return ConversionVerdict.NoResult;
        }

        pages.Add(await File.ReadAllTextAsync(written, Encoding.UTF8, limit));
        return ConversionVerdict.Done;
    }

    /// <summary>
    /// Runs one of the programs, within its limits where a limiter is named.
    /// </summary>
    /// <param name="command">The program.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="folder">The folder of the run.</param>
    /// <param name="result">The file it writes.</param>
    /// <param name="maxResultBytes">The largest file it may write.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>How it ended.</returns>
    private Task<ConversionOutcome> RunAsync(string command, string[] arguments, string folder, string? result, long maxResultBytes, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_options.LimiterCommand))
        {
            var memory = _options.MemoryMegabytes * 1024L * 1024;
            arguments = [string.Create(CultureInfo.InvariantCulture, $"--as={memory}"), string.Create(CultureInfo.InvariantCulture, $"--fsize={maxResultBytes}"), "--core=0", command, .. arguments];
            command = _options.LimiterCommand;
        }

        return ProgramRunner.RunAsync(
            new ProgramCall(command, arguments, folder, LongestPage) { Result = result, MaxResultBytes = maxResultBytes, KeptOutput = KeptOutput, Variables = _variables },
            cancellationToken);
    }

    /// <summary>
    /// Tells the log how Tesseract failed, in its own words: they name the data it misses, never what a scan says.
    /// </summary>
    /// <param name="outcome">How it ended.</param>
    private void ReportTesseract(ConversionOutcome outcome)
    {
        if (outcome.Verdict != ConversionVerdict.Done)
        {
            LogTesseractFailed(outcome.Verdict, outcome.ExitCode, outcome.Said);
        }
    }

    /// <summary>
    /// Tells the log how one of Poppler's programs failed. What it said is left out: its complaints quote the file.
    /// </summary>
    /// <param name="outcome">How it ended.</param>
    private void ReportPoppler(ConversionOutcome outcome)
    {
        if (outcome.Verdict != ConversionVerdict.Done)
        {
            LogPopplerFailed(outcome.Verdict, outcome.ExitCode);
        }
    }

    /// <summary>
    /// Logs a page Tesseract gave nothing for, or that it does not answer at all.
    /// </summary>
    /// <param name="verdict">How it ended.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="said">What it wrote on its error stream.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Tesseract gave no result: {Verdict}, exit code {ExitCode}: {Said}")]
    private partial void LogTesseractFailed(ConversionVerdict verdict, int exitCode, string said);

    /// <summary>
    /// Logs a PDF or a page Poppler gave nothing for.
    /// </summary>
    /// <param name="verdict">How it ended.</param>
    /// <param name="exitCode">The exit code.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Poppler gave no result for a PDF: {Verdict}, exit code {ExitCode}")]
    private partial void LogPopplerFailed(ConversionVerdict verdict, int exitCode);

    /// <summary>
    /// Logs a program that could not be run.
    /// </summary>
    /// <param name="exception">The reason.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A scan could not be read: a program of the recognition or its folder cannot be used")]
    private partial void LogNotRun(Exception exception);

    /// <summary>
    /// Logs a folder that stayed.
    /// </summary>
    /// <param name="exception">The reason.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A folder of a recognition could not be deleted")]
    private partial void LogNotDeleted(Exception exception);
}
