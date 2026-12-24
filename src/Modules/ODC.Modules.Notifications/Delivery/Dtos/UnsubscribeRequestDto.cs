using System.ComponentModel.DataAnnotations;
using ODC.Modules.Notifications.Delivery.Services;

namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// The address of an unsubscribe link. The token is all it holds: nothing of the account can be read from it.
/// </summary>
/// <param name="Token">The token of the e-mail.</param>
public sealed record UnsubscribeRequestDto([Display(Name = "Посилання для відписки"), MaxLength(UnsubscribeTokens.MaxLength)] string? Token);
