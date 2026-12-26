using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Packages.Commands.UpdateAnnex;

/// <summary>
/// Changes an annex of a draft or a rejected document.
/// </summary>
/// <param name="DocumentId">The main document.</param>
/// <param name="AnnexId">The annex.</param>
/// <param name="Revision">The revision of the annex the change was made from.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="DocumentTypeId">The type.</param>
/// <param name="Fields">The values of the type's own fields.</param>
/// <param name="File">A new file, or <see langword="null"/> to keep the current one.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record UpdateAnnexCommand(
    Guid DocumentId,
    Guid AnnexId,
    int Revision,
    string Title,
    string? Description,
    Guid DocumentTypeId,
    IReadOnlyList<DocumentFieldInput> Fields,
    FileUpload? File = null) : ICommand<Result>;
