namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A row of the list of documents for another module: what the register shows, never a file.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="TypeId">The type.</param>
/// <param name="Type">The name of the type.</param>
/// <param name="Status">The life-cycle state.</param>
/// <param name="Author">The author's name.</param>
/// <param name="Unit">The unit's name.</param>
/// <param name="CreatedAt">When it was registered.</param>
/// <param name="SubmittedAt">When it was sent along its route.</param>
/// <param name="DueAt">The deadline of the current stage.</param>
/// <param name="AwaitedRole">What it waits for from the reader, if it does.</param>
/// <param name="SignedCount">How many have acted.</param>
/// <param name="SignersCount">How many the route waits for in all.</param>
/// <param name="Tags">The tags.</param>
/// <param name="AnnexCount">How many annexes it has.</param>
public sealed record DocumentSummaryDto(
    Guid Id,
    string? RegistrationNumber,
    string Title,
    Guid TypeId,
    string Type,
    string Status,
    string Author,
    string Unit,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? DueAt,
    string? AwaitedRole,
    int SignedCount,
    int SignersCount,
    IReadOnlyList<string> Tags,
    int AnnexCount);
