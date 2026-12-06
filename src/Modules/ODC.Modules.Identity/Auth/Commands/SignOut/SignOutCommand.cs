using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.SignOut;

/// <summary>
/// The request.
/// </summary>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record SignOutCommand : ICommand<Result>;
