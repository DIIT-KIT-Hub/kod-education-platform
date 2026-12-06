using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;

/// <summary>
/// The request.
/// </summary>
/// <param name="Flow">The activation of this browser.</param>
/// <param name="NewPassword">The password (Identity validators, breached-password check).</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record SetActivationPasswordCommand(ActivationFlow Flow, string? NewPassword) : ICommand<Result<User>>;
