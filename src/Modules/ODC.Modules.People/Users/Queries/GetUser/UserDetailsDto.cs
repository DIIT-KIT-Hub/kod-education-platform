namespace ODC.Modules.People.Users.Queries.GetUser;

/// <summary>
/// Full information about a user account.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="LastName">The last name.</param>
/// <param name="FirstName">The first name.</param>
/// <param name="MiddleName">The patronymic.</param>
/// <param name="FullName">The full name.</param>
/// <param name="PhoneNumber">The phone number.</param>
/// <param name="TaxNumber">The registration number of the taxpayer's account card (РНОКПП), when entered; shown only to the person and to whoever may change the account as a whole.</param>
/// <param name="HasTaxNumber">Whether the account has a taxpayer number: without it the person cannot sign (shown to every reader of the card, so whoever manages the person learns why).</param>
/// <param name="IsActive">Whether the account is active.</param>
/// <param name="TwoFactorEnabled">Whether the authenticator is enrolled.</param>
/// <param name="AwaitsActivation">Whether the account waits for its owner to activate it (no password yet).</param>
/// <param name="IsLockedOut">Whether the account is temporarily locked out.</param>
/// <param name="CreatedAt">The creation moment.</param>
/// <param name="LastSignInAt">The last sign-in moment.</param>
/// <param name="Positions">The positions.</param>
/// <param name="GrantedPermissions">Individually granted permissions.</param>
/// <param name="DeniedPermissions">Individually denied permissions.</param>
/// <param name="EffectivePermissions">The resulting permissions.</param>
/// <param name="CanEditAccount">Whether the current user may change the account as a whole: personal data, e-mail, status and individual permissions.</param>
/// <param name="CanEditPositions">Whether the current user may change the positions in the organizations they manage.</param>
/// <param name="CanManageSecurity">Whether the current user may reset the password and authenticator and end the sign-ins.</param>
/// <param name="PhotoId">The profile photo, if uploaded.</param>
/// <param name="LockedOutUntil">Until when wrong second-factor codes lock the account out everywhere (<see cref="IsLockedOut"/>), if they do now.</param>
/// <param name="NewDevicesLockedUntil">Until when wrong passwords from everywhere lock the sign-in on devices the account has not signed in on
/// before, if they do now (its known devices still sign in).</param>
/// <param name="ActivationPausedUntil">Until when the account gets no activation codes after too many wrong ones, if it is paused now.</param>
/// <param name="LongActivationCodes">Whether the wrong activation codes reached the ceiling: the account is sent only long codes until a new invitation or a password reset.</param>
/// <param name="SecondFactorFailures">The wrong second-factor codes (and wrong current passwords) in a row: past the threshold every lock lasts twice as long, until a completed sign-in, a right code or an administrator's unlock.</param>
/// <param name="PasskeyCount">How many passkeys the owner added: each signs in without the password and the code; a reset of the password or the authenticator removes them all.</param>
/// <param name="EmailConfirmed">Whether the owner proved the address (the activation, or the code e-mailed to an address changed since); until then the account's e-mails to it name nobody.</param>
/// <param name="TaxNumberConfirmed">Whether the owner bound the taxpayer number to this account by a signature of the cabinet's statement; shown with the number only (null where the number is not shown).</param>
/// <param name="TaxNumberConfirmedAt">When that signature bound it, shown with the number only.</param>
/// <param name="TaxNumberHolders">The other accounts that hold the same taxpayer number, for a platform administrator only (they resolve who the number belongs to); null for anyone else.</param>
/// <param name="CanReadTaxNumberEvidence">Whether the reader may read the signed statements that bound the account's numbers (a platform administrator: <c>GET /api/v1/signing/tax-number-evidence/{id}</c>, audited).</param>
/// <param name="ProvisionedBy">The connection of the organization's identity system that created the account (SCIM), if one did.</param>
/// <param name="Revision">The revision a change of the card names.</param>
public sealed record UserDetailsDto(
    Guid Id,
    string Email,
    string LastName,
    string FirstName,
    string? MiddleName,
    string FullName,
    string? PhoneNumber,
    string? TaxNumber,
    bool HasTaxNumber,
    bool IsActive,
    bool TwoFactorEnabled,
    bool AwaitsActivation,
    bool IsLockedOut,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSignInAt,
    IReadOnlyList<UserPositionDto> Positions,
    IReadOnlyList<string> GrantedPermissions,
    IReadOnlyList<string> DeniedPermissions,
    IReadOnlyList<string> EffectivePermissions,
    bool CanEditAccount,
    bool CanEditPositions,
    bool CanManageSecurity,
    Guid? PhotoId,
    DateTimeOffset? LockedOutUntil,
    DateTimeOffset? NewDevicesLockedUntil,
    DateTimeOffset? ActivationPausedUntil,
    bool LongActivationCodes,
    int SecondFactorFailures,
    int PasskeyCount,
    bool EmailConfirmed,
    bool? TaxNumberConfirmed,
    DateTimeOffset? TaxNumberConfirmedAt,
    IReadOnlyList<TaxNumberHolderDto>? TaxNumberHolders,
    bool CanReadTaxNumberEvidence,
    ProvisionedByDto? ProvisionedBy,
    string Revision);
