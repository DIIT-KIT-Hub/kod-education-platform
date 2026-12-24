using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;

/// <summary>
/// Adds an annex to a draft or a rejected document.
/// </summary>
/// <param name="DocumentId">The main document.</param>
/// <param name="File">The file of the annex.</param>
/// <param name="Title">The title (none: «Додаток N до …»).</param>
/// <param name="Description">The description.</param>
/// <param name="DocumentTypeId">The type (none: the main document's, with the values of its fields unless others are given).</param>
/// <param name="Fields">The values of the type's own fields.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record AddAnnexCommand(
    Guid DocumentId,
    FileUpload File,
    string? Title = null,
    string? Description = null,
    Guid? DocumentTypeId = null,
    IReadOnlyList<DocumentFieldInput>? Fields = null) : ICommand<Result<Guid>>;
