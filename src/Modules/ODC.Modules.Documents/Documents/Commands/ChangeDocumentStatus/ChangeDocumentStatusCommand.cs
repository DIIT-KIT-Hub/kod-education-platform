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
/// <param name="Revision">The revision the author was shown: a sending needs it, the other changes do not read it.</param>
/// <param name="AnnexRevisions">The annexes the author was shown, in their order, with their revisions: a sending needs them all.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
public sealed record ChangeDocumentStatusCommand(
    Guid Id,
    DocumentStatus Status,
    int? Revision = null,
    IReadOnlyList<AnnexRevision>? AnnexRevisions = null) : ICommand<Result>;
