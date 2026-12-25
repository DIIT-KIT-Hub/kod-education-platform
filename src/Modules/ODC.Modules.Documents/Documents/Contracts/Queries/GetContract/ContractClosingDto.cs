using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// How a contract was closed.
/// </summary>
/// <param name="Closure">Terminated or carried out.</param>
/// <param name="Day">On which day.</param>
/// <param name="Reason">Why; whoever sees the document only as a participant is told none.</param>
/// <param name="ClosedBy">Who recorded it.</param>
/// <param name="ClosedAt">When it was recorded.</param>
public sealed record ContractClosingDto(ContractClosure Closure, DateOnly Day, string? Reason, string? ClosedBy, DateTimeOffset ClosedAt);
