using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListDestructionActs;

/// <summary>
/// An act of destruction in a list.
/// </summary>
/// <param name="Id">The act.</param>
/// <param name="Name">Its number.</param>
/// <param name="State">The state.</param>
/// <param name="PreparedAt">When it was prepared.</param>
/// <param name="PreparedByName">Who prepared it.</param>
/// <param name="CaseCount">How many cases it names.</param>
/// <param name="DocumentCount">How many documents they held.</param>
/// <param name="IsApprovedByExpert">Whether the expert commission approved it.</param>
/// <param name="IsApprovedByHead">Whether the head approved it.</param>
/// <param name="ExpiresAt">Until when it may be carried out.</param>
public sealed record DestructionActListItemDto(
    Guid Id,
    string Name,
    DestructionActState State,
    DateTimeOffset PreparedAt,
    string PreparedByName,
    int CaseCount,
    int DocumentCount,
    bool IsApprovedByExpert,
    bool IsApprovedByHead,
    DateTimeOffset? ExpiresAt);
