using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Templates.Commands.UpdateDocumentTemplate;

/// <summary>
/// Changes a template: its name, whether authors may choose it and, optionally, its file.
/// </summary>
/// <param name="Id">The template.</param>
/// <param name="Name">The name.</param>
/// <param name="IsActive">Whether authors may choose it.</param>
/// <param name="File">A new file, or <see langword="null"/> to keep the current one.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record UpdateDocumentTemplateCommand(Guid Id, string Name, bool IsActive, FileUpload? File) : ICommand<Result>;
