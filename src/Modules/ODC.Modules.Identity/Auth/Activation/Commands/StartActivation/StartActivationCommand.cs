using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;

/// <summary>
/// Sends a code to the address.
/// </summary>
/// <param name="Email">The e-mail.</param>
/// <param name="Current">The activation this browser already holds (its cookie), if any.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record StartActivationCommand(string? Email, ActivationFlow? Current = null) : ICommand<Result<ActivationStart>>;
