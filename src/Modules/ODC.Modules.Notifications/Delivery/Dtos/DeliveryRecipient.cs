using ODC.Modules.Notifications.Delivery.Domain;

namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// The recipient of a delivery: what a channel needs of the account, read when the delivery is made.
/// </summary>
/// <param name="UserId">The account.</param>
/// <param name="Name">The full name.</param>
/// <param name="Email">The address.</param>
/// <param name="EmailConfirmed">Whether the owner proved the address: no other one is told anything.</param>
/// <param name="IsActive">Whether the account is active.</param>
/// <param name="Language">The language, or <see langword="null"/> for the cabinet's own.</param>
/// <param name="Preferences">How the person wants to be told.</param>
internal sealed record DeliveryRecipient(
    Guid UserId,
    string Name,
    string? Email,
    bool EmailConfirmed,
    bool IsActive,
    string? Language,
    DeliveryPreferences Preferences);
