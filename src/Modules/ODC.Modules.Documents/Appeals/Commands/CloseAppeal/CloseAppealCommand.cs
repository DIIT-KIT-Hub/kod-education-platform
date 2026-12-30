using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.CloseAppeal;

/// <summary>
/// Closes an appeal with its outcome: after the signed answer, or with the day and the way of an answer given without a document.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Outcome">What came of it.</param>
/// <param name="AnsweredOn">The day of an answer without a document.</param>
/// <param name="Note">How it was answered.</param>
/// <param name="Revision">The revision that was shown.</param>
/// <param name="AnsweredTime">The Kyiv time of such an answer; an urgent request needs it.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record CloseAppealCommand(Guid Id, AppealOutcome Outcome, DateOnly? AnsweredOn, string? Note, int Revision, TimeOnly? AnsweredTime = null) : ICommand<Result>;
