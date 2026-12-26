using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Dtos;

/// <summary>
/// A line of a book. Every index is there, so nothing looks missing; of a document the reader does not see there is only its
/// index and day.
/// </summary>
/// <param name="Id">The identifier of the line, unique within its journal; it tells no more of a withheld document than its index.</param>
/// <param name="Index">The registration index.</param>
/// <param name="RegisteredOn">The day of the registration.</param>
/// <param name="IsWithheld">Whether the reader does not see the document.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="Title">The title.</param>
/// <param name="Summary">What it is about.</param>
/// <param name="Correspondent">The correspondent or the addressees.</param>
/// <param name="CorrespondentNumber">The number the correspondent gave it.</param>
/// <param name="CorrespondentDate">The date the correspondent gave it.</param>
/// <param name="Way">How it arrived or is sent.</param>
/// <param name="Status">Where the document stands.</param>
/// <param name="Registrar">Who registered it, or <see langword="null"/> when the cabinet did as its route ended.</param>
/// <param name="DestructionAct">The number of the act the document was destroyed by, or <see langword="null"/> for one that exists.</param>
public sealed record JournalEntryDto(
    string Id,
    string Index,
    DateOnly RegisteredOn,
    bool IsWithheld,
    Guid? DocumentId,
    string? Title,
    string? Summary,
    string? Correspondent,
    string? CorrespondentNumber,
    DateOnly? CorrespondentDate,
    CorrespondenceWay? Way,
    DocumentStatus? Status,
    string? Registrar,
    string? DestructionAct);
