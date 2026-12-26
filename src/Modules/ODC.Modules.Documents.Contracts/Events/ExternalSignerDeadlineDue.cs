using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// It is time to remind a person without an account, invited to sign a document, of the deadline of their stage. It names nobody: the
/// reaction reads the invitation again, and one that ended, was answered or got another deadline meanwhile is reminded of no more.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="InvitationId">The invitation.</param>
/// <param name="DueAt">The deadline.</param>
/// <param name="Day">The Kyiv day the reminder is for: it is not sent on another one.</param>
[IntegrationEvent("documents.external-deadline-due")]
public sealed record ExternalSignerDeadlineDue(Guid DocumentId, Guid InvitationId, DateTimeOffset DueAt, DateOnly Day) : IIntegrationEvent;
