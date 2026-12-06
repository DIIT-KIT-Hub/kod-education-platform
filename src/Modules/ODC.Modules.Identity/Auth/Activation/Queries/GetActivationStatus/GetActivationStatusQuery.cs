using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Activation.Queries.GetActivationStatus;

/// <summary>
/// The state of the activation of this browser.
/// </summary>
/// <param name="Flow">The activation read from the cookie.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record GetActivationStatusQuery(ActivationFlow Flow) : IQuery<ActivationStatus>;
