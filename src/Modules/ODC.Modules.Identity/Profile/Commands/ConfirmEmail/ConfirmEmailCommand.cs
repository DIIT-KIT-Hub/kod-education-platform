using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.ConfirmEmail;

/// <summary>
/// Confirms the account's address with the code e-mailed to it (review R1-X01).
/// </summary>
/// <param name="Token">The token <c>POST /api/v1/profile/email/code</c> answered.</param>
/// <param name="Code">The code the owner typed.</param>
[NoPermission("The person's own account: the handler reads only theirs.")]
public sealed record ConfirmEmailCommand(string Token, string Code) : ICommand<Result>;
