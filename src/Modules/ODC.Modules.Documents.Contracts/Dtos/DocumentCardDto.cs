namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A document as its reader sees it, for another module: the facts and the route. No file, no description, no comment and no reason of a refusal.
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
/// <param name="CompletedAt">When the route ended.</param>
/// <param name="Stages">The stages of the route in order.</param>
/// <param name="Signatures">The signatures in force.</param>
/// <param name="AnnulledSignatureCount">How many signatures no longer count.</param>
/// <param name="Tags">The tags.</param>
/// <param name="Links">The linked documents the reader sees.</param>
/// <param name="AnnexCount">How many annexes it has.</param>
/// <param name="MainDocumentId">The main document of an annex.</param>
public sealed record DocumentCardDto(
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
    DateTimeOffset? CompletedAt,
    IReadOnlyList<DocumentCardStageDto> Stages,
    IReadOnlyList<DocumentCardSignatureDto> Signatures,
    int AnnulledSignatureCount,
    IReadOnlyList<string> Tags,
    IReadOnlyList<DocumentCardLinkDto> Links,
    int AnnexCount,
    Guid? MainDocumentId);
