using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;

/// <summary>
/// Adds a type of documents of the organization's own.
/// </summary>
/// <param name="Code">The stable code.</param>
/// <param name="Name">The name.</param>
/// <param name="Settings">Everything else of the type.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record CreateDocumentTypeCommand(string Code, string Name, DocumentTypeSettings Settings) : ICommand<Result<Guid>>;
