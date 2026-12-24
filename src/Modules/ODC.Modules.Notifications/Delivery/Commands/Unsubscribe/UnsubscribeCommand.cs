using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Delivery.Commands.Unsubscribe;

/// <summary>
/// The request.
/// </summary>
/// <param name="Token">The token of the e-mail's link.</param>
[NoPermission("The token of the e-mail decides, without a sign-in: it can only stop e-mails to the account it was made for.")]
public sealed record UnsubscribeCommand(string? Token) : ICommand<Result<UnsubscribedDto>>;
