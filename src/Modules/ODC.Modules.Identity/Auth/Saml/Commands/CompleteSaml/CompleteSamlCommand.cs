using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Saml.Commands.CompleteSaml;

/// <summary>
/// The answer of a SAML 2.0 provider, as the browser brought it; nothing of it is trusted.
/// </summary>
/// <param name="Response">The answer, in base64.</param>
/// <param name="State">The state of the request.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record CompleteSamlCommand(string? Response, string? State) : ICommand<string>;
