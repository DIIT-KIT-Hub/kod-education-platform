namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;

/// <summary>
/// Where the visit of this browser stands.
/// </summary>
/// <param name="RequestToken">The antiforgery token of the visit.</param>
/// <param name="Visit">The visit, or <see langword="null"/> while no code in force was entered.</param>
public sealed record ExternalSessionDto(string RequestToken, ExternalVisitDto? Visit);
