using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.SignIn;

/// <summary>
/// The request.
/// </summary>
/// <param name="Email">The e-mail.</param>
/// <param name="Password">The password.</param>
/// <param name="RememberMe">Whether the sign-in survives the browser session.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record SignInCommand(string? Email, string? Password, bool RememberMe) : ICommand<Result<LoginResponseDto>>;
