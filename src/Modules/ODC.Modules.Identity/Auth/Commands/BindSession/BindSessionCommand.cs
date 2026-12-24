using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.BindSession;

/// <summary>
/// Binds the sign-in of the request to the key its browser made (W3C Device Bound Session Credentials).
/// </summary>
/// <param name="SignInId">The sign-in of the request.</param>
/// <param name="Proof">The browser's proof, as it was sent.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record BindSessionCommand(Guid SignInId, string? Proof) : ICommand<Result<SessionInstructionsDto>>;
