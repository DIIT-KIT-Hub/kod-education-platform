using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.UpdateDocument;

/// <summary>
/// Changes a draft or a rejected document: details, route and, optionally, the file.
/// </summary>
/// <param name="Id">The document identifier.</param>
/// <param name="Revision">The revision the change was made from.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="DocumentTypeId">The type.</param>
/// <param name="OrganizationUnitId">The unit the document belongs to.</param>
/// <param name="Stages">The stages of the route in order.</param>
/// <param name="Signature">The author's choice of the signature every signer makes.</param>
/// <param name="Submit">Whether to send the document for signing after saving.</param>
/// <param name="File">A new file, or <see langword="null"/> to keep the current one.</param>
/// <param name="Fields">The values of the type's own fields.</param>
/// <param name="Tags">The tags.</param>
/// <param name="CounterpartyIds">The counterparties the document names.</param>
/// <param name="Source">The template or the text the cabinet makes the file of, instead of an uploaded file.</param>
/// <param name="AnnexRevisions">The annexes the author was shown, in their order, with their revisions: read only when the document is
/// sent with this change.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record UpdateDocumentCommand(
    Guid Id,
    int Revision,
    string Title,
    string? Description,
    Guid DocumentTypeId,
    Guid OrganizationUnitId,
    IReadOnlyList<RouteStage> Stages,
    SignatureChoiceDto Signature,
    bool Submit,
    FileUpload? File,
    IReadOnlyList<DocumentFieldInput>? Fields = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<Guid>? CounterpartyIds = null,
    DocumentSource? Source = null,
    IReadOnlyList<AnnexRevision>? AnnexRevisions = null) : ICommand<Result>;
