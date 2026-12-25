using ODC.Modules.Documents.Documents.External.Services;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.EnterInvitationCode;

/// <summary>
/// Begins the visit of a person who has the code of an invitation.
/// </summary>
/// <param name="Code">The code as it was typed.</param>
[NoPermission("anybody with the code of a letter: its 125 random bits open only the question whose key they have")]
public sealed record EnterInvitationCodeCommand(string Code) : ICommand<Result<ExternalSession>>;
