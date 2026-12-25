using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.SigningTurn;

/// <summary>
/// Gives up the turn.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.Sign, Permissions.Documents.Seal)]
public sealed record EndSigningTurnCommand(Guid Id) : ICommand<Result>;
