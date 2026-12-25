namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A link to another document the reader sees.
/// </summary>
/// <param name="DocumentId">The other document.</param>
/// <param name="Kind">The kind of the link.</param>
/// <param name="IsIncoming">Whether the other document made it.</param>
/// <param name="RegistrationNumber">The other document's number.</param>
/// <param name="Title">Its title.</param>
/// <param name="Status">Its life-cycle state.</param>
public sealed record DocumentCardLinkDto(
    Guid DocumentId,
    string Kind,
    bool IsIncoming,
    string? RegistrationNumber,
    string Title,
    string Status);
