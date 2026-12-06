using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;

/// <summary>
/// The request.
/// </summary>
/// <param name="Flow">The activation of this browser.</param>
/// <param name="Code">The code.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record VerifyActivationCodeCommand(ActivationFlow Flow, string? Code) : ICommand<Result<ActivatedAccount>>;
