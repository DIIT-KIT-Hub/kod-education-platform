using System.ComponentModel.DataAnnotations;
using ODC.Modules.Notifications.Push.Domain;

namespace ODC.Modules.Notifications.Push.Dtos;

/// <summary>
/// The browser that turns its notifications off, as it knows itself.
/// </summary>
/// <param name="Endpoint">The address of its subscription.</param>
public sealed record PushRemovalRequestDto(
    [Display(Name = "Адреса підписки браузера"), Required, MaxLength(PushSubscription.EndpointMaxLength)] string Endpoint);
