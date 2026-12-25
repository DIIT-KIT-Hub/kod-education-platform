using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.CountAcquaintanceRecipients;

/// <summary>
/// Counts the people a choice comes to, before a round begins.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Recipients">What the people are chosen by.</param>
/// <param name="RequiresSignature">Whether they will sign.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record CountAcquaintanceRecipientsQuery(Guid DocumentId, IReadOnlyList<RecipientChoice> Recipients, bool RequiresSignature) : IQuery<Result<AcquaintanceCountDto>>;
