using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.RestoreDocument;

/// <summary>
/// The request: whoever may archive a document takes it back — the author (<c>documents.create</c>) or a holder of
/// <c>documents.manage</c>.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
public sealed record RestoreDocumentCommand(Guid Id) : ICommand<Result>;
