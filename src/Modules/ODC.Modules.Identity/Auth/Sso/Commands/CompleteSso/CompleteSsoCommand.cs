using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Sso.Commands.CompleteSso;

/// <summary>
/// The answer of a provider, as the browser brought it; nothing of it is trusted.
/// </summary>
/// <param name="Code">The code to exchange.</param>
/// <param name="State">The state of the request.</param>
/// <param name="Error">The provider's refusal.</param>
/// <param name="Issuer">The issuer the answer names (RFC 9207).</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record CompleteSsoCommand(string? Code, string? State, string? Error, string? Issuer) : ICommand<string>;
