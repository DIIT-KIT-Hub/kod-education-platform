using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.RenewSession;

/// <summary>
/// Renews a sign-in with the key of its device (W3C Device Bound Session Credentials).
/// </summary>
/// <param name="SessionId">The sign-in the browser renews, as it named it.</param>
/// <param name="HasProof">Whether the request carried a proof at all: one without it only asks for a challenge.</param>
/// <param name="Proof">The proof, or <see langword="null"/> when it could not be read.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record RenewSessionCommand(string? SessionId, bool HasProof, string? Proof) : ICommand<Result<RenewalAnswer>>;
