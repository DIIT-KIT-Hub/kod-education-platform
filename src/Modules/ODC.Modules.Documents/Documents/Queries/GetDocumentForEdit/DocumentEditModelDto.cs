using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// The current data of a document opened in the editor.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Type">The type (shown even when it is offered no more).</param>
/// <param name="Status">The life-cycle state (draft or rejected).</param>
/// <param name="Unit">The unit (shown even when it is no longer among the author's units).</param>
/// <param name="Signature">The signature every signer makes.</param>
/// <param name="Stages">The stages of the route in order.</param>
/// <param name="File">The current file.</param>
/// <param name="SignedBy">
/// Whose signatures on the current file are kept while the file is not replaced: the participants, and of a step addressed
/// to a position or a group its unit or the group.
/// </param>
/// <param name="Fields">The values of the type's own fields.</param>
/// <param name="Tags">The tags in the alphabetical order.</param>
/// <param name="Counterparties">The counterparties in the alphabetical order (shown even when they are offered no more).</param>
/// <param name="TemplateId">The template the cabinet makes the file from.</param>
/// <param name="BodyHtml">The text the cabinet makes the file of.</param>
/// <param name="AwaitsFile">Whether the file is to be made anew before the document may be sent.</param>
/// <param name="Revision">The revision of the document, which its change names.</param>
public sealed record DocumentEditModelDto(
    Guid Id,
    string? RegistrationNumber,
    string Title,
    string? Description,
    DocumentTypeRefDto Type,
    DocumentStatus Status,
    UnitOptionDto Unit,
    SignatureProfileDto Signature,
    IReadOnlyList<RouteStageEditDto> Stages,
    DocumentFileInfoDto File,
    IReadOnlyList<Guid> SignedBy,
    IReadOnlyList<DocumentFieldValueDto> Fields,
    IReadOnlyList<string> Tags,
    IReadOnlyList<CounterpartyRefDto> Counterparties,
    Guid? TemplateId,
    string? BodyHtml,
    bool AwaitsFile,
    int Revision);
