using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;

/// <summary>
/// Moves the deadline of the stage a document waits on: its author (<c>documents.create</c>) or a holder of
/// <c>documents.manage</c> where the document belongs.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Day">The new last day, in Kyiv time.</param>
/// <param name="Reason">Why.</param>
/// <param name="ShownSending">When the document the person was shown had been sent.</param>
/// <param name="ShownStage">The stage the person was shown as the current one.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
public sealed record MoveDeadlineCommand(Guid Id, DateOnly Day, string Reason, DateTimeOffset ShownSending, int ShownStage) : ICommand<Result>;
