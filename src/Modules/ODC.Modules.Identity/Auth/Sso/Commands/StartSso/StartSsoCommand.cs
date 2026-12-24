using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Sso.Commands.StartSso;

/// <summary>
/// Begins a sign-in at a provider.
/// </summary>
/// <param name="ProviderId">The provider.</param>
/// <param name="ReturnUrl">The page the person wanted.</param>
/// <param name="RememberMe">Whether they asked to stay signed in.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record StartSsoCommand(Guid ProviderId, string? ReturnUrl, bool RememberMe) : ICommand<Result<SsoStartDto>>;
