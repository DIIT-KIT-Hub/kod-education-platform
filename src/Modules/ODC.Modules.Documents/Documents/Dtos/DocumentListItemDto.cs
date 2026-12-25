using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Search.Dtos;
using ODC.Modules.Documents.DocumentTypes.Dtos;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A row of the document registry.
/// </summary>
/// <param name="Id">The document identifier.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Type">The type.</param>
/// <param name="Status">The life-cycle state.</param>
/// <param name="AuthorName">The author's name.</param>
/// <param name="UnitName">The unit name.</param>
/// <param name="CreatedAt">The creation moment.</param>
/// <param name="SignedCount">How many participants have done what the route asks of them (signed, approved, acknowledged).</param>
/// <param name="SignersCount">How many participants the route asks for something (those who are only told of the document are not counted).</param>
/// <param name="AwaitedRole">What the document waits for from the current user now, or <see langword="null"/>.</param>
/// <param name="CanAct">Whether the current user may do that now: it waits for them and they hold the permission it needs.</param>
/// <param name="SubmittedAt">When the document was last sent along its route: a decision names the sending it was made on.</param>
/// <param name="AuthorPhotoId">The author's profile photo.</param>
/// <param name="ArchivedFrom">The state an archived document had, else <see langword="null"/>.</param>
/// <param name="DueAt">The deadline of those the document waits for now (<see langword="null"/> without one, and once the
/// document is not on its route).</param>
/// <param name="Tags">The tags in the alphabetical order.</param>
/// <param name="AnnexCount">How many annexes the document has: its row stands for all of them.</param>
/// <param name="PackageId">The main document of an annex, which is decided on there, else <see langword="null"/>.</param>
/// <param name="Origin">Whether it was made in the cabinet or signed elsewhere and brought in.</param>
/// <param name="Snippet">Where the searched words stand in the text, when the document was found by its text.</param>
/// <param name="Acquaintance">The round of acquaintance that waits for the current user, if there is one (the earliest due).</param>
public sealed record DocumentListItemDto(
    Guid Id,
    string? RegistrationNumber,
    string Title,
    DocumentTypeRefDto Type,
    DocumentStatus Status,
    string AuthorName,
    string UnitName,
    DateTimeOffset CreatedAt,
    int SignedCount,
    int SignersCount,
    ParticipantRole? AwaitedRole,
    bool CanAct,
    DateTimeOffset? SubmittedAt,
    Guid? AuthorPhotoId,
    DocumentStatus? ArchivedFrom,
    DateTimeOffset? DueAt,
    IReadOnlyList<string> Tags,
    int AnnexCount = 0,
    Guid? PackageId = null,
    DocumentOrigin Origin = DocumentOrigin.Created,
    DocumentSnippetDto? Snippet = null,
    AwaitedAcquaintanceDto? Acquaintance = null);
