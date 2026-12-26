using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Indexes the texts of a world's documents the way the background service does, without its pauses.
/// </summary>
internal static class SearchIndex
{
    /// <summary>
    /// Works through one batch.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="batchSize">The most files of the batch.</param>
    /// <param name="maxTextBytes">The most bytes of text kept of a file.</param>
    /// <param name="storage">The storage (the world's by default).</param>
    /// <param name="log">Keeps the warnings about the files (nobody by default).</param>
    /// <param name="interceptors">What watches the commands of the round.</param>
    /// <returns>How many files were read, or <see langword="null"/> when another server holds the lock.</returns>
    public static async Task<int?> RunAsync(DocumentWorld world, int batchSize = 50, int maxTextBytes = 1024 * 1024, IFileStorage? storage = null, ILogger<TextExtraction>? log = null, params IInterceptor[] interceptors)
    {
        await using var db = world.OpenContext(interceptors);
        using var extraction = new TextExtraction(PdfLimits.Default, maxTextBytes, log ?? NullLogger<TextExtraction>.Instance);
        var indexer = new DocumentIndexer(
            db,
            storage ?? world.Files,
            extraction,
            Options.Create(new SearchOptions { BatchSize = batchSize, LongestPause = TimeSpan.Zero }),
            world.Clock,
            NullLogger<DocumentIndexer>.Instance);
        return await indexer.RunAsync(TestContext.Current.CancellationToken);
    }
}
