using ODC.Modules.Identity.Profile.Dtos;

namespace ODC.Modules.Identity.Auth.Queries.GetAuthContext;

/// <summary>
/// The signed-in user as the access token describes them, with the colours they chose for the interface.
/// </summary>
/// <param name="Id">The user identifier.</param>
/// <param name="Email">The e-mail address (login).</param>
/// <param name="FullName">The full name.</param>
/// <param name="ShortName">The name with initials.</param>
/// <param name="PhotoId">The profile photo; the cabinet cannot be used until there is one.</param>
/// <param name="Permissions">The effective permission codes.</param>
/// <param name="Colors">The person's own colours of the interface (read from the database: the token does not carry them).</param>
public sealed record CurrentUserResponseDto(
    Guid Id,
    string Email,
    string FullName,
    string ShortName,
    Guid? PhotoId,
    IReadOnlyList<string> Permissions,
    InterfaceColorsDto Colors);
