using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.StartPasskeyStepUp;

/// <summary>
/// The person begins confirming with a passkey that it is them (audit AUTH-01).
/// </summary>
[NoPermission("The person's own data: the handler offers only their passkeys.")]
public sealed record StartPasskeyStepUpCommand : ICommand<Result<PasskeyOptionsDto>>;
