using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.NoteDisagreements;

/// <summary>
/// Changes the note on the disagreements of a contract. Who may do it is the handler's rule (<c>ContractDesk</c>): the
/// responsible person may hold no other permission.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Note">The note; none removes it.</param>
/// <param name="ShownChangedAt">When the card the user was shown had been changed last.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record NoteDisagreementsCommand(Guid Id, string? Note, DateTimeOffset ShownChangedAt) : ICommand<Result>;
