using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;

/// <summary>
/// The person connects the new authenticator in place of the former one (audit AUTH-01).
/// </summary>
/// <param name="Token">The token <c>POST /api/v1/profile/authenticator</c> answered.</param>
/// <param name="Code">The first code of the new application.</param>
[NoPermission("The person's own data: the handler changes only theirs.")]
public sealed record ReplaceAuthenticatorCommand(string Token, string Code) : ICommand<Result<IReadOnlyList<string>>>;
