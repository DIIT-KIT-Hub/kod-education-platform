using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;

/// <summary>
/// E-mails a code that confirms the account's unproven address (review R1-X01).
/// </summary>
/// <param name="PreviousToken">The token of the code the browser holds (review R1-Y03: the new token accepts that code
/// too), or <see langword="null"/>.</param>
[NoPermission("The person's own account: the handler reads only theirs.")]
public sealed record SendEmailConfirmationCommand(string? PreviousToken = null) : ICommand<Result<EmailConfirmationDto>>;
