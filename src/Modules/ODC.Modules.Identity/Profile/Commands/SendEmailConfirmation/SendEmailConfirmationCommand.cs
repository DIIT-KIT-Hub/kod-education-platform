using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;

/// <summary>
/// E-mails a code that confirms the account's unproven address (review R1-X01).
/// </summary>
[NoPermission("The person's own account: the handler reads only theirs.")]
public sealed record SendEmailConfirmationCommand : ICommand<Result<EmailConfirmationDto>>;
