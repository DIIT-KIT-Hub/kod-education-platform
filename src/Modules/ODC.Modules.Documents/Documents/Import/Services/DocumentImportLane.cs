using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Import.Options;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// The server's lane of the import: how many files signed elsewhere are inspected at once, so they leave the processors to the
/// signatures of documents.
/// </summary>
/// <param name="options">The settings of the import.</param>
internal sealed class DocumentImportLane(IOptions<ImportOptions> options)
    : SigningLane(options.Value.ConcurrentChecks, TimeSpan.FromSeconds(options.Value.CheckWaitSeconds))
{
    /// <summary>
    /// The error code of a file that got no turn.
    /// </summary>
    public const string ImportBusyCode = "import_busy";
}
