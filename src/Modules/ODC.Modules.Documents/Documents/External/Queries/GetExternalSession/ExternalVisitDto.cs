namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;

/// <summary>
/// The visit of a person without an account. Of the document it tells nothing: whoever holds the code has not shown who they
/// are yet.
/// </summary>
/// <param name="Stage">How far they got.</param>
/// <param name="Organization">The organization that invited.</param>
/// <param name="NeedsTaxNumber">Whether the key's certificate must carry a taxpayer number the author named.</param>
/// <param name="NeedsEdrpou">Whether it must carry the code of an organization the author named.</param>
public sealed record ExternalVisitDto(ExternalStage Stage, string Organization, bool NeedsTaxNumber, bool NeedsEdrpou);
