using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.DeleteDocument;

/// <summary>
/// The request: deleting an own draft needs <c>documents.create</c>, another author's <c>documents.manage</c> —
/// powers of people who work in the organization, never of a guest (review R2-T01).
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
public sealed record DeleteDocumentCommand(Guid Id) : ICommand<Result>;
