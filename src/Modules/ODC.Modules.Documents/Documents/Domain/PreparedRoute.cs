namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A route of a request, checked and ready for the document.
/// </summary>
/// <param name="Stages">The whole route with its conditions as the base routes write them.</param>
/// <param name="Decision">What of it the document goes along, or the whole route while it is only saved.</param>
internal sealed record PreparedRoute(IReadOnlyList<RouteStage> Stages, RouteDecision Decision);
