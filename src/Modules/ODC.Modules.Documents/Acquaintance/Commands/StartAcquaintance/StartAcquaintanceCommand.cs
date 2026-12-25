using ODC.Modules.Documents.Acquaintance.Services;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;

/// <summary>
/// Begins a round of acquaintance with a completed document. Its author, whoever manages it and whoever holds
/// <c>documents.acquaint</c> over its unit may.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Recipients">What the people are chosen by.</param>
/// <param name="DueDay">The last day in Kyiv time, if there is one.</param>
/// <param name="Note">What they are told.</param>
/// <param name="RequiresSignature">Whether they sign the acknowledgement.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record StartAcquaintanceCommand(Guid DocumentId, IReadOnlyList<RecipientChoice> Recipients, DateOnly? DueDay, string? Note, bool RequiresSignature) : ICommand<Result<Guid>>;
