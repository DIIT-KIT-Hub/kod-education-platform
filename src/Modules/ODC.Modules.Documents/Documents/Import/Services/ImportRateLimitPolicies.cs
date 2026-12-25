using ODC.Modules.Documents.Documents.Import.Options;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// The names of the rate limits of the import (<see cref="ImportRateLimitOptions"/>).
/// </summary>
internal static class ImportRateLimitPolicies
{
    /// <summary>
    /// The imports of a person.
    /// </summary>
    public const string DocumentImports = "document-imports";

    /// <summary>
    /// The repeated checks of a person.
    /// </summary>
    public const string DocumentImportChecks = "document-import-checks";
}
