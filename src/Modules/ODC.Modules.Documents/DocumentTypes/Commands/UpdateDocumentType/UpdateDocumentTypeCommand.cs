using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;

/// <summary>
/// Changes a type of documents. Documents keep their numbers, and their fields until they are saved again.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Name">The name (a built-in type keeps its own).</param>
/// <param name="Settings">Everything else of the type.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record UpdateDocumentTypeCommand(Guid Id, string Name, DocumentTypeSettings Settings, string? Revision = null) : ICommand<Result>;
