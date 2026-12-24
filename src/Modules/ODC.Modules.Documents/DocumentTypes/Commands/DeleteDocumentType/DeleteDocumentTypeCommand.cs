using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;

/// <summary>
/// Deletes a type of documents of the organization's own that no document has.
/// </summary>
/// <param name="Id">The type.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record DeleteDocumentTypeCommand(Guid Id) : ICommand<Result>;
