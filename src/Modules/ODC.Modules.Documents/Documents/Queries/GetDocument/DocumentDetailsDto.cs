using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Documents.Annulment.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// Full information about a document.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Type">The type.</param>
/// <param name="Status">The life-cycle state.</param>
/// <param name="Signature">The signature every signer makes.</param>
/// <param name="Author">The author.</param>
/// <param name="Unit">The unit.</param>
/// <param name="File">The file metadata.</param>
/// <param name="CreatedAt">The creation moment.</param>
/// <param name="SubmittedAt">The moment it was sent along its route (a decision without a signature names it).</param>
/// <param name="CompletedAt">The moment the route completed.</param>
/// <param name="Stages">The stages of the route in order.</param>
/// <param name="Signatures">The collected signatures.</param>
/// <param name="Actions">The actions available to the current user.</param>
/// <param name="CombinedSignatureId">The signature whose file holds the document with every signature (the newest one of a
/// cumulative format), or <see langword="null"/>.</param>
/// <param name="AnnulledSignatures">The signatures that no longer count because the document changed after them.</param>
/// <param name="Refusals">The refusals of people who were taken off the route or asked again since.</param>
/// <param name="ArchivedFrom">The state an archived document had, else <see langword="null"/>.</param>
/// <param name="Fields">The values of the type's own fields in their order.</param>
/// <param name="Tags">The tags in the alphabetical order.</param>
/// <param name="Counterparties">The counterparties in the alphabetical order; a person of another organization is told none.</param>
/// <param name="AnnexCount">How many annexes the document has (<c>GET /documents/{id}/annexes</c> lists them).</param>
/// <param name="MainDocument">The main document of an annex: the annex is sent, decided on and archived there. For any
/// other document <see langword="null"/>.</param>
/// <param name="ActingFor">The absent participant in whose place the actions are, when they are not the user's own.</param>
/// <param name="Origin">Whether it was made in the cabinet or signed elsewhere and brought in: then it has no route, and its signatures are told
/// by its import.</param>
/// <param name="RegisteredOn">The day a journal took the document, or <see langword="null"/>: its number is then of the day it
/// was created.</param>
/// <param name="IsContract">Whether the document has a card of a contract the user is shown
/// (<c>GET /documents/{id}/contract</c>).</param>
/// <param name="Annulment">Its annulment by agreement of the parties, under way or completed.</param>
/// <param name="Annuls">The document this one is an act of annulment of, if it is one.</param>
/// <param name="SkippedStages">The stages left out as the document was last sent, since it did not meet their conditions; a guest is told
/// none.</param>
/// <param name="Revision">The revision of the document, which its change names: told only to its author while they may change it.</param>
/// <param name="AnnulmentParties">Who would be asked to agree to the annulment of the document: told only to whoever may begin one. None
/// when nobody signed or approved it, so nobody can agree.</param>
/// <param name="AnnexRevisions">The annexes in their order with their revisions, which the sending of the document names with its own:
/// told like <paramref name="Revision"/>, else none.</param>
public sealed record DocumentDetailsDto(
    Guid Id,
    string? RegistrationNumber,
    string Title,
    string? Description,
    DocumentTypeRefDto Type,
    DocumentStatus Status,
    SignatureProfileDto Signature,
    UserRefDto Author,
    UnitRefDto Unit,
    DocumentFileInfoDto File,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<DocumentStageDto> Stages,
    IReadOnlyList<DocumentSignatureItemDto> Signatures,
    DocumentActionsDto Actions,
    Guid? CombinedSignatureId,
    IReadOnlyList<AnnulledSignatureItemDto> AnnulledSignatures,
    IReadOnlyList<DocumentRefusalItemDto> Refusals,
    DocumentStatus? ArchivedFrom,
    IReadOnlyList<DocumentFieldValueDto> Fields,
    IReadOnlyList<string> Tags,
    IReadOnlyList<CounterpartyRefDto> Counterparties,
    int AnnexCount,
    MainDocumentDto? MainDocument,
    ActingForDto? ActingFor,
    DocumentOrigin Origin,
    DateOnly? RegisteredOn,
    bool IsContract,
    DocumentAnnulmentDto? Annulment,
    AnnulledByActDto? Annuls,
    IReadOnlyList<SkippedStageDto> SkippedStages,
    int? Revision,
    IReadOnlyList<AnnulmentPartyDto> AnnulmentParties,
    IReadOnlyList<AnnexRevisionDto> AnnexRevisions);
