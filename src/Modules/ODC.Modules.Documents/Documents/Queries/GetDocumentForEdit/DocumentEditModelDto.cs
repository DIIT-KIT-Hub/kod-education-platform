using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// The current data of a document opened in the editor.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Status">The life-cycle state (draft or rejected).</param>
/// <param name="Unit">The unit (shown even when it is no longer among the author's units).</param>
/// <param name="SigningMode">The signing order.</param>
/// <param name="Signature">The signature every signer makes.</param>
/// <param name="Signers">The signers in signing order.</param>
/// <param name="File">The current file.</param>
/// <param name="SignedBy">The signers whose signatures on the current file are kept while the file is not replaced.</param>
public sealed record DocumentEditModelDto(
    Guid Id,
    string RegistrationNumber,
    string Title,
    string? Description,
    DocumentKind Kind,
    DocumentStatus Status,
    UnitOptionDto Unit,
    SigningMode SigningMode,
    SignatureProfileDto Signature,
    IReadOnlyList<UserLookupItemDto> Signers,
    DocumentFileInfoDto File,
    IReadOnlyList<Guid> SignedBy);
