using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;

/// <summary>
/// The request: the author's own transitions need <c>documents.create</c>, archiving another author's document
/// <c>documents.manage</c> — powers of people who work in the organization, never of a guest (review R2-T01).
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Status">The target state: in signing, draft or archived.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
public sealed record ChangeDocumentStatusCommand(Guid Id, DocumentStatus Status) : ICommand<Result>;
