using ODC.Modules.Documents.Composition.Options;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// The name of the rate limit policy of the files the cabinet makes.
/// </summary>
internal static class CompositionRateLimitPolicies
{
    /// <summary>
    /// The files made: at most <see cref="CompositionRateLimitOptions.DocumentCompositions"/> per person in an hour.
    /// </summary>
    public const string DocumentCompositions = "document-compositions";
}
