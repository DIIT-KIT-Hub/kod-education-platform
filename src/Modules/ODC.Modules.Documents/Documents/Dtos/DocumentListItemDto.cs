using ODC.Modules.Documents.Documents.Domain;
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
/// <param name="AuthorPhotoId">The author's profile photo.</param>
/// <param name="ArchivedFrom">The state an archived document had, else <see langword="null"/>.</param>
/// <param name="Tags">The tags in the alphabetical order.</param>
public sealed record DocumentListItemDto(
    Guid Id,
    string RegistrationNumber,
    string Title,
    DocumentTypeRefDto Type,
    DocumentStatus Status,
    string AuthorName,
    string UnitName,
    DateTimeOffset CreatedAt,
    int SignedCount,
    int SignersCount,
    ParticipantRole? AwaitedRole,
    Guid? AuthorPhotoId,
    DocumentStatus? ArchivedFrom,
    IReadOnlyList<string> Tags);
