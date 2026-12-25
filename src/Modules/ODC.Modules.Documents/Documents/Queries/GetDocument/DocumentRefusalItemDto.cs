namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A refusal to sign or approve that no longer stands on the route.
/// </summary>
/// <param name="Id">The refusal.</param>
/// <param name="UserId">Who refused.</param>
/// <param name="FullName">Their name.</param>
/// <param name="Reason">The reason they gave.</param>
/// <param name="RefusedAt">When they refused.</param>
/// <param name="ActedFor">The absent participant in whose place they refused.</param>
public sealed record DocumentRefusalItemDto(Guid Id, Guid UserId, string FullName, string Reason, DateTimeOffset RefusedAt, string? ActedFor);
