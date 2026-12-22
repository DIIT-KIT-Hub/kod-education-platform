using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// Full information about a document.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Status">The life-cycle state.</param>
/// <param name="SigningMode">The signing order.</param>
/// <param name="Signature">The signature every signer makes.</param>
/// <param name="Author">The author.</param>
/// <param name="Unit">The unit.</param>
/// <param name="File">The file metadata.</param>
/// <param name="CreatedAt">The creation moment.</param>
/// <param name="SubmittedAt">The moment it was sent for signing.</param>
/// <param name="CompletedAt">The moment the route completed.</param>
/// <param name="Signers">The signing route.</param>
/// <param name="Signatures">The collected signatures.</param>
/// <param name="Actions">The actions available to the current user.</param>
/// <param name="CombinedSignatureId">The signature whose file holds the document with every signature (the newest one of a
/// cumulative format), or <see langword="null"/>.</param>
/// <param name="AnnulledSignatures">The signatures that no longer count because the document changed after them.</param>
/// <param name="Refusals">The refusals of people who were taken off the route or asked again since.</param>
/// <param name="ArchivedFrom">The state an archived document had, else <see langword="null"/>.</param>
public sealed record DocumentDetailsDto(
    Guid Id,
    string RegistrationNumber,
    string Title,
    string? Description,
    DocumentKind Kind,
    DocumentStatus Status,
    SigningMode SigningMode,
    SignatureProfileDto Signature,
    UserRefDto Author,
    UnitRefDto Unit,
    DocumentFileInfoDto File,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<DocumentSignerItemDto> Signers,
    IReadOnlyList<DocumentSignatureItemDto> Signatures,
    DocumentActionsDto Actions,
    Guid? CombinedSignatureId,
    IReadOnlyList<AnnulledSignatureItemDto> AnnulledSignatures,
    IReadOnlyList<DocumentRefusalItemDto> Refusals,
    DocumentStatus? ArchivedFrom);
