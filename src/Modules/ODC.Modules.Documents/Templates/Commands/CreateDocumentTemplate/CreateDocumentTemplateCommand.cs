using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Templates.Commands.CreateDocumentTemplate;

/// <summary>
/// Adds a template to a type of documents.
/// </summary>
/// <param name="TypeId">The type of documents.</param>
/// <param name="Name">The name.</param>
/// <param name="File">The file (.docx).</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record CreateDocumentTemplateCommand(Guid TypeId, string Name, FileUpload File) : ICommand<Result<Guid>>;
