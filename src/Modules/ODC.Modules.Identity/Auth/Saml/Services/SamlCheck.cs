using ODC.Modules.Identity.Auth.Sso.Services;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// The outcome of the check of a provider's answer.
/// </summary>
/// <param name="Identity">Whom it proves, or <see langword="null"/> when it was refused.</param>
/// <param name="AssertionId">The identifier of the assertion, which is accepted once.</param>
/// <param name="Problem">Why it was refused: a constant of the code for the log, nothing of the answer.</param>
internal sealed record SamlCheck(SsoIdentity? Identity, string? AssertionId, string? Problem);
