using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.ExternalSigningTurn;

/// <summary>
/// Takes, or renews, the signing turn of an invited person.
/// </summary>
[NoPermission("the invited person, once their key proved who they are; the handler checks it")]
public sealed record BeginExternalTurnCommand : ICommand<Result<SigningSessionDto>>;
