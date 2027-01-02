using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The extraction of texts over a folder of real files (<c>tools/ScanAccuracy</c>): what the cabinet makes of each file of a
/// collected corpus, as the worker would index it. Skipped unless <c>ODC_TEXT_CORPUS</c> names the folder.
/// </summary>
public sealed class TextCorpusTests
{
    /// <summary>
    /// The variable that names the folder of the files.
    /// </summary>
    private const string CorpusVariable = "ODC_TEXT_CORPUS";

    /// <summary>
    /// The variable that names the folder of the answers (the report <c>extraction.jsonl</c> and <c>texts/</c>).
    /// </summary>
    private const string OutputVariable = "ODC_TEXT_CORPUS_OUT";

    /// <summary>
    /// The types of files the run reads.
    /// </summary>
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".jpg", ".jpeg", ".png" };

    /// <summary>
    /// The exception of the file being read on this flow of execution.
    /// </summary>
    private static readonly AsyncLocal<Failure?> Current = new();

    [Fact]
    public async Task No_file_of_a_corpus_ends_with_a_failure_nobody_foresaw()
    {
        var corpus = Environment.GetEnvironmentVariable(CorpusVariable);
        var output = Environment.GetEnvironmentVariable(OutputVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(output), $"{CorpusVariable} and {OutputVariable} name no folders.");
        var texts = Path.Combine(output, "texts");
        _ = Directory.CreateDirectory(texts);
        var report = Path.Combine(output, "extraction.jsonl");

        // A run goes on where the one before stopped.
        var done = new HashSet<string>(StringComparer.Ordinal);
        if (File.Exists(report))
        {
            foreach (var line in File.ReadLines(report))
            {
                using var known = JsonDocument.Parse(line);
                _ = done.Add(known.RootElement.GetProperty("path").GetString()!);
            }
        }

        var files = Directory.EnumerateFiles(corpus, "*", SearchOption.AllDirectories)
            .Where(static file => Extensions.Contains(Path.GetExtension(file)))
            .Select(file => (Full: file, Relative: Path.GetRelativePath(corpus, file).Replace('\\', '/')))
            .Where(file => !done.Contains(file.Relative))
            .OrderBy(static file => file.Relative, StringComparer.Ordinal)
            .ToList();

        var concurrency = Math.Max(2, Environment.ProcessorCount / 2);
        using var extraction = new TextExtraction(PdfLimits.Default, DocumentText.MaxTextBytes, new FailureLogger(), keepsLines: false, concurrency);
        var lines = new BlockingCollection<string>();
        var unexpected = 0;
        var writer = Task.Run(
            () =>
            {
                using var file = new StreamWriter(report, append: true, new UTF8Encoding(false));
                foreach (var line in lines.GetConsumingEnumerable())
                {
                    file.WriteLine(line);
                    file.Flush();
                }
            },
            TestContext.Current.CancellationToken);

        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = TestContext.Current.CancellationToken }, async (file, cancellationToken) =>
        {
            var failure = new Failure();
            Current.Value = failure;
            var watch = Stopwatch.StartNew();
            var extracted = await extraction.ExtractAsync(file.Full, _ => Task.FromResult<Stream>(File.OpenRead(file.Full)), cancellationToken);
            watch.Stop();
            var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(file.Relative)))[..24];
            if (extracted.Text is { } text)
            {
                await File.WriteAllTextAsync(Path.Combine(texts, $"{name}.txt"), text, cancellationToken);
            }

            if (extracted.FailureCode == TextFailureCodes.Unexpected)
            {
                _ = Interlocked.Increment(ref unexpected);
            }

            var reason = extracted.State == DocumentTextState.Failed && Path.GetExtension(file.Full).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? await Task.Run(() => ReasonOf(file.Full), cancellationToken)
                : null;

            lines.Add(
                JsonSerializer.Serialize(new
                {
                    path = file.Relative,
                    name,
                    bytes = new FileInfo(file.Full).Length,
                    state = extracted.State.ToString(),
                    failure = extracted.FailureCode,
                    reason,
                    isTruncated = extracted.IsTruncated,
                    isSparse = extracted.IsSparse,
                    isScan = Scans.IsScan(file.Full, extracted),
                    characters = extracted.Text?.Length ?? 0,
                    letters = extracted.Text?.Count(char.IsLetter) ?? 0,
                    milliseconds = watch.ElapsedMilliseconds,
                    exception = failure.Exception is { } exception ? $"{exception.GetType().Name}: {exception.Message}" : null,
                    at = failure.Exception?.StackTrace?.Split('\n').FirstOrDefault()?.Trim(),
                }),
                cancellationToken);
        });

        lines.CompleteAdding();
        await writer;
        Assert.Equal(0, unexpected);
    }

    /// <summary>
    /// Why the reader refuses a PDF, in its own words.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The message of the refusal, or <see langword="null"/> when it reads the file this time.</returns>
    private static string? ReasonOf(string path)
    {
        try
        {
            _ = PdfTextReader.Read(File.ReadAllBytes(path), new TextCollector(DocumentText.MaxTextBytes, keepsLines: false), PdfLimits.Default, out _);
            return null;
        }
        catch (TextExtractionException exception)
        {
            return exception.InnerException?.Message ?? exception.Message;
        }
    }

    /// <summary>
    /// Where the exception of one file is kept.
    /// </summary>
    private sealed class Failure
    {
        /// <summary>
        /// Gets or sets what the extraction logged about the file.
        /// </summary>
        public Exception? Exception { get; set; }
    }

    /// <summary>
    /// A logger that keeps the exception of the file being read.
    /// </summary>
    private sealed class FailureLogger : ILogger<TextExtraction>
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (exception is not null && Current.Value is { } failure)
            {
                failure.Exception = exception;
            }
        }
    }
}
