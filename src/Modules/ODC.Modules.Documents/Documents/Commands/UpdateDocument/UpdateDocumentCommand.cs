using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.UpdateDocument;

/// <summary>
/// Changes a draft or a rejected document: details, signing route and, optionally, the file.
/// </summary>
/// <param name="Id">The document identifier.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Kind">The kind.</param>
/// <param name="OrganizationUnitId">The unit the document belongs to.</param>
/// <param name="SigningMode">The signing order.</param>
/// <param name="SignerIds">The signers in signing order.</param>
/// <param name="Signature">The author's choice of the signature every signer makes.</param>
/// <param name="Submit">Whether to send the document for signing after saving.</param>
/// <param name="File">A new file, or <see langword="null"/> to keep the current one.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record UpdateDocumentCommand(
    Guid Id,
    string Title,
    string? Description,
    DocumentKind Kind,
    Guid OrganizationUnitId,
    SigningMode SigningMode,
    IReadOnlyList<Guid> SignerIds,
    SignatureChoiceDto Signature,
    bool Submit,
    FileUpload? File) : ICommand<Result>;
