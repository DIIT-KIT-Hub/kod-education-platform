using ODC.Modules.Documents.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Commands.SigningTurn;

/// <summary>
/// Takes the turn.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.Sign)]
public sealed record BeginSigningTurnCommand(Guid Id) : ICommand<Result<SigningSessionDto>>;
