using System.ComponentModel.DataAnnotations;
using ODC.Modules.Notifications.Push.Domain;

namespace ODC.Modules.Notifications.Push.Dtos;

/// <summary>
/// The subscription a browser made.
/// </summary>
/// <param name="Endpoint">The address at the push service.</param>
/// <param name="P256dh">The public key of the browser (base64url).</param>
/// <param name="Auth">The secret of the browser (base64url).</param>
public sealed record PushSubscriptionRequestDto(
    [Display(Name = "Адреса підписки браузера"), Required, MaxLength(PushSubscription.EndpointMaxLength)] string Endpoint,
    [Display(Name = "Ключ браузера"), Required, MaxLength(PushSubscription.P256dhMaxLength + 1)] string P256dh,
    [Display(Name = "Секрет браузера"), Required, MaxLength(PushSubscription.AuthMaxLength + 2)] string Auth);
