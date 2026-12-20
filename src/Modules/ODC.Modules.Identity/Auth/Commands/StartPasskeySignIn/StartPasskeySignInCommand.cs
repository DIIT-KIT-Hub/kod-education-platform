using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.StartPasskeySignIn;

/// <summary>
/// The request.
/// </summary>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record StartPasskeySignInCommand : ICommand<Result<PasskeyOptionsDto>>;
