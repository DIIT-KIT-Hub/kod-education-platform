using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Import.Commands.ImportDocuments;

/// <summary>
/// Brings in documents signed outside the cabinet, or only checks their files.
/// </summary>
/// <param name="Commit">Whether the documents are created.</param>
/// <param name="OrganizationUnitId">The unit they are registered in.</param>
/// <param name="DocumentTypeId">Their type, unless one names its own.</param>
/// <param name="Items">The documents; none (a form without any binds no list at all) to take every file.</param>
/// <param name="Files">The files.</param>
[RequirePermission(Permissions.Documents.Import)]
public sealed record ImportDocumentsCommand(
    bool Commit,
    Guid OrganizationUnitId,
    Guid? DocumentTypeId,
    IReadOnlyList<ImportItemInputDto>? Items,
    IReadOnlyList<FileUpload> Files) : ICommand<Result<ImportReportDto>>
{
    /// <summary>
    /// The most signed files of one import; each may come with its original.
    /// </summary>
    public const int MaxFiles = 20;
}
