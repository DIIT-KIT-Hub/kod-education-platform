using ODC.Modules.Documents.Templates.Options;

namespace ODC.Modules.Documents.Templates.Services;

/// <summary>
/// The name of the rate limit policy of the templates of documents.
/// </summary>
internal static class DocumentTemplateRateLimitPolicies
{
    /// <summary>
    /// The changes: at most <see cref="DocumentTemplateRateLimitOptions.DocumentTemplates"/> per person in an hour.
    /// </summary>
    public const string DocumentTemplates = "document-templates";
}
