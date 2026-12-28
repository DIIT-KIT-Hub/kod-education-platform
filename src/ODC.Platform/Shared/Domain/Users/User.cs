using Microsoft.AspNetCore.Identity;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Domain.Users;

/// <summary>
/// A person who can sign in to the cabinet: a staff member, an external user or an administrator.
/// Accounts are created only by administrators (there is no self-registration) without a password; the owner activates
/// the account from the sign-in page (<see cref="AwaitsActivation"/>).
/// </summary>
public sealed class User : IdentityUser<Guid>, IAuditable
{
    /// <summary>
    /// Maximum length of name parts.
    /// </summary>
    public const int NamePartMaxLength = 64;

    /// <summary>
    /// Maximum length of an e-mail address.
    /// </summary>
    public const int EmailMaxLength = 256;

    /// <summary>
    /// The index of the taxpayer numbers (not unique: an administrator who cannot see another organization's accounts
    /// learns nothing of the numbers typed there, so two accounts may hold the same number until one proves it).
    /// </summary>
    public const string TaxNumberIndex = "ix_users_tax_number";

    /// <summary>
    /// The unique index of the confirmed taxpayer numbers (<see cref="TaxNumberConfirmedAt"/>): the number a certificate
    /// carries ties a signature to one account only, the one whose owner first signed the cabinet's statement of the
    /// number with it (reviews R2-Q01, R2-V01).
    /// </summary>
    public const string ConfirmedTaxNumberIndex = "ix_users_confirmed_tax_number";

    /// <summary>
    /// The end of the address of an erased account (<see cref="Anonymize"/>): a domain no mail reaches (RFC 6761).
    /// </summary>
    public const string AnonymizedDomain = "@anonymized.invalid";

    /// <summary>
    /// The last name of an erased account (<see cref="Anonymize"/>): with <see cref="AnonymizedFirstName"/> it names nobody.
    /// </summary>
    public const string AnonymizedLastName = "Знеособлений";

    /// <summary>
    /// The first name of an erased account (<see cref="Anonymize"/>).
    /// </summary>
    public const string AnonymizedFirstName = "користувач";

    /// <summary>
    /// Initializes a new instance of the <see cref="User"/> class.
    /// </summary>
    /// <param name="email">The e-mail address, also used as the login.</param>
    /// <param name="lastName">The last name (прізвище).</param>
    /// <param name="firstName">The first name (ім'я).</param>
    /// <param name="middleName">The patronymic (по батькові).</param>
    public User(string email, string lastName, string firstName, string? middleName)
    {
        Id = Guid.CreateVersion7();
        var normalizedEmail = Guard.Text(email, EmailMaxLength, "Електронна пошта").ToLowerInvariant();
        Email = normalizedEmail;
        UserName = normalizedEmail;
        LastName = Guard.Text(lastName, NamePartMaxLength, "Прізвище");
        FirstName = Guard.Text(firstName, NamePartMaxLength, "Ім'я");
        MiddleName = Guard.OptionalText(middleName, NamePartMaxLength, "По батькові");
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="User"/> class for EF Core materialization.
    /// </summary>
    private User()
    {
        LastName = string.Empty;
        FirstName = string.Empty;
    }

    /// <summary>
    /// Gets the last name.
    /// </summary>
    public string LastName { get; private set; }

    /// <summary>
    /// Gets the first name.
    /// </summary>
    public string FirstName { get; private set; }

    /// <summary>
    /// Gets the patronymic.
    /// </summary>
    public string? MiddleName { get; private set; }

    /// <summary>
    /// Gets the full name in the official Ukrainian order: «Прізвище Ім'я По батькові».
    /// </summary>
    public string FullName => PersonName.Full(LastName, FirstName, MiddleName);

    /// <summary>
    /// Gets the short name with initials: «Прізвище І. П.».
    /// </summary>
    public string ShortName => PersonName.Short(LastName, FirstName, MiddleName);

    /// <summary>
    /// Gets a value indicating whether the account may sign in.
    /// </summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>
    /// Gets a value indicating whether the account waits for its owner to activate it: it has no password yet (a new
    /// account, or an administrator reset the password). The owner proves the e-mail with a one-time code and chooses
    /// a password; nobody else ever knows it.
    /// </summary>
    public bool AwaitsActivation => PasswordHash is null;

    /// <summary>
    /// Gets a value indicating whether the personal data was erased (<see cref="Anonymize"/>).
    /// </summary>
    public bool IsAnonymized => string.Equals(Email, $"{Id:N}{AnonymizedDomain}", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the moment of the last successful sign-in (the sign-in is audited as an event of its own).
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? LastSignInAt { get; private set; }

    /// <summary>
    /// Gets the chosen interface language (<see cref="Languages"/>), or <see langword="null"/> when the user has not chosen one.
    /// </summary>
    public string? Language { get; private set; }

    /// <summary>
    /// Gets the profile photo (a <see cref="Media.MediaFile"/>), or <see langword="null"/> until the user uploads one.
    /// The cabinet cannot be used without a photo.
    /// </summary>
    public Guid? PhotoId { get; private set; }

    /// <summary>
    /// Gets the wrong activation codes entered for the account since its last invitation (every code request together):
    /// every time they reach the limit again, the account gets no codes for a pause that grows
    /// (<see cref="ActivationPausedUntil"/>).
    /// </summary>
    public int ActivationFailures { get; private set; }

    /// <summary>
    /// Gets until when the account gets no activation codes after too many wrong ones (anyone who knows the address can
    /// type wrong codes, so this is a pause that ends by itself; after the overall ceiling,
    /// <see cref="LongActivationCodes"/>, there are no pauses any more).
    /// </summary>
    public DateTimeOffset? ActivationPausedUntil { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the wrong activation codes of the account reached the overall ceiling since its
    /// last invitation: from then on it is sent only long codes that nobody guesses, and wrong codes pause it no more
    /// (review R1-T02: the pauses alone would allow a few guesses a day forever; review R1-N01: a ceiling that blocked
    /// the account until an administrator let anyone who knows the address lock the owner out). A new invitation, a
    /// password reset or a completed activation returns to the short codes.
    /// </summary>
    public bool LongActivationCodes { get; private set; }

    /// <summary>
    /// Gets when the owner was last told by e-mail that wrong second-factor codes (or wrong current passwords) locked the
    /// account (review R1-V03), or <see langword="null"/>. Written by <c>AccountLockout</c> in the save that queues the
    /// notice, so a notice is sent once per lock and at most once per <c>Authentication:Lockout:NoticeInterval</c>.
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? LockoutNoticeSentAt { get; internal set; }

    /// <summary>
    /// Gets when the owner was last told by e-mail that somebody entered the right password but a wrong code in a browser the
    /// account never signed in from (audit AUTH-03), or <see langword="null"/>. Written by <c>AccountLockout</c> in the save
    /// that queues the notice, at most once a day.
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? SecondFactorNoticeSentAt { get; internal set; }

    /// <summary>
    /// Gets when an administrator reset the authenticator of an account that kept its password (audit AUTH-02), or
    /// <see langword="null"/>. Until the owner connects a new one, the password alone connects none: a code e-mailed to the
    /// account's address is asked for as well. An activation, which proves the mailbox itself, ends it too.
    /// </summary>
    public DateTimeOffset? AuthenticatorResetAt { get; private set; }

    /// <summary>
    /// Gets the registration number of the taxpayer's account card (РНОКПП), entered by an administrator: a signature is
    /// accepted only with a certificate that carries the same number (<see cref="Users.TaxNumber"/>), so without it the
    /// person cannot sign. Unique among the confirmed numbers (<see cref="ConfirmedTaxNumberIndex"/>); an administrator
    /// is refused a number only when another account they may see holds it. Personal data, so the audit records only
    /// that it changed.
    /// </summary>
    [AuditMask]
    public string? TaxNumber { get; private set; }

    /// <summary>
    /// Gets when the owner signed the cabinet's statement of <see cref="TaxNumber"/> (the challenge of
    /// <c>ConfirmTaxNumber</c>, review R2-V01) with a key whose certificate carries it: the key's holder proved the
    /// number is theirs, and from then on no other account signs under it (<see cref="ConfirmedTaxNumberIndex"/>). No
    /// document signature or file of the signing tool sets it (reviews R2-V01, R2-W03). Written by that slice in one
    /// atomic statement with a new concurrency stamp, beside the evidence it keeps; a new number starts unconfirmed.
    /// </summary>
    public DateTimeOffset? TaxNumberConfirmedAt { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; set; }

    /// <inheritdoc />
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>
    /// Updates the personal data.
    /// </summary>
    /// <param name="lastName">The last name.</param>
    /// <param name="firstName">The first name.</param>
    /// <param name="middleName">The patronymic.</param>
    /// <param name="phoneNumber">The contact phone number.</param>
    public void UpdatePersonalData(string lastName, string firstName, string? middleName, string? phoneNumber)
    {
        LastName = Guard.Text(lastName, NamePartMaxLength, "Прізвище");
        FirstName = Guard.Text(firstName, NamePartMaxLength, "Ім'я");
        MiddleName = Guard.OptionalText(middleName, NamePartMaxLength, "По батькові");
        PhoneNumber = Guard.OptionalText(phoneNumber, 32, "Телефон");
    }

    /// <summary>
    /// Sets the registration number of the taxpayer's account card (РНОКПП); an empty value removes it. Another number
    /// than the stored one is unconfirmed until its owner signs the cabinet's statement of it (<see cref="TaxNumberConfirmedAt"/>).
    /// </summary>
    /// <param name="taxNumber">The number: ten digits.</param>
    public void SetTaxNumber(string? taxNumber)
    {
        var normalized = Users.TaxNumber.Normalize(taxNumber);
        if (!string.Equals(normalized, TaxNumber, StringComparison.Ordinal))
        {
            TaxNumber = normalized;
            TaxNumberConfirmedAt = null;
        }
    }

    /// <summary>
    /// Moves the account to another e-mail address, which is also the sign-in name. An address that really changes (not
    /// only its case) is unproven until the owner confirms it (review R1-X01: <c>EmailConfirmed</c> false; the
    /// confirmation in the profile or the activation proves it), so the account's e-mails to it name nobody.
    /// </summary>
    /// <param name="email">The new address (already normalized: lower case, trimmed).</param>
    /// <returns><see langword="true"/> when the address really changed.</returns>
    public bool ChangeEmail(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        var changed = !string.Equals(email, Email, StringComparison.OrdinalIgnoreCase);
        Email = email;
        UserName = email;
        if (changed)
        {
            EmailConfirmed = false;
        }

        return changed;
    }

    /// <summary>
    /// Writes the account's address in its normalized form (review R1-Z04: the start's repair of accounts made before the
    /// rule): the same mailbox under another spelling of its domain, so whether the address is proven stays, like the
    /// password and the sessions. A request that loaded the account before loses its save (a new concurrency stamp).
    /// </summary>
    /// <param name="email">The normalized address.</param>
    /// <param name="lookupKey">The key Identity finds the account by.</param>
    public void RewriteEmail(string email, string lookupKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(lookupKey);
        Email = email;
        UserName = email;
        NormalizedEmail = lookupKey;
        NormalizedUserName = lookupKey;
        ConcurrencyStamp = Guid.NewGuid().ToString();
    }

    /// <summary>
    /// Activates or blocks the account. An erased account (<see cref="Anonymize"/>) is never activated again, whoever
    /// asks — the card, the import or a provisioning connection (review R5-D03): a restore of the platform from a backup
    /// of before the erasure would erase it once more, with whatever was entered into it since.
    /// </summary>
    /// <param name="isActive">The new state.</param>
    /// <exception cref="DomainException">An erased account is being activated.</exception>
    public void SetActive(bool isActive)
    {
        if (isActive && IsAnonymized)
        {
            throw new DomainException(Texts.T("Цей обліковий запис знеособлено: його дані стерто, і ним більше не користуються. Якщо людина повернулася, створіть для неї новий обліковий запис."));
        }

        IsActive = isActive;
    }

    /// <summary>
    /// Records a successful sign-in.
    /// </summary>
    /// <param name="moment">The sign-in moment.</param>
    public void RecordSignIn(DateTimeOffset moment) => LastSignInAt = moment;

    /// <summary>
    /// Sets the interface language.
    /// </summary>
    /// <param name="language">A supported language code (<see cref="Languages"/>).</param>
    public void SetLanguage(string language)
        => Language = Languages.Normalize(language) ?? throw new DomainException(Texts.T("Такої мови інтерфейсу немає. Оберіть українську або англійську."));

    /// <summary>
    /// Sets the profile photo.
    /// </summary>
    /// <param name="photoId">The uploaded avatar image.</param>
    public void SetPhoto(Guid photoId) => PhotoId = photoId;

    /// <summary>
    /// Removes the profile photo whose file can no longer be read (the platform's key declared lost, review R5-Y01): the
    /// person is asked for a new one at their next request, like a new account.
    /// </summary>
    public void RemovePhoto() => PhotoId = null;

    /// <summary>
    /// Takes the person out of the account (audit finding DB-13): a name that names nobody, an address under a domain no
    /// mail reaches (RFC 6761: <c>.invalid</c>) made of the account's identifier, no phone, photo or taxpayer number, and
    /// nothing to sign in with.
    /// </summary>
    public void Anonymize()
    {
        LastName = AnonymizedLastName;
        FirstName = AnonymizedFirstName;
        MiddleName = null;
        PhoneNumber = null;
        PhoneNumberConfirmed = false;
        PhotoId = null;
        SetTaxNumber(null);
        TaxNumberConfirmedAt = null;
        var address = $"{Id:N}{AnonymizedDomain}";
        RewriteEmail(address, address.ToUpperInvariant());
        EmailConfirmed = false;
        PasswordHash = null;
        TwoFactorEnabled = false;
        SecurityStamp = Guid.NewGuid().ToString();
        ResetActivationFailures();
    }

    /// <summary>
    /// Counts an activation code check (reserved before the code is compared, review R1-V01: a right code takes it back
    /// with <see cref="ReleaseActivationFailure"/>). Each time the wrong codes reach the limit again the account pauses: the first
    /// pause, then twice as long each time, at most the longest one (without overflow for any setting, review R1-T05);
    /// once they reach the ceiling the account is sent only long codes (<see cref="LongActivationCodes"/>) and never
    /// pauses again: a long code cannot be guessed, so further wrong codes are only counted.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <param name="limit">The wrong codes that start a pause.</param>
    /// <param name="ceiling">The wrong codes after which the account gets only long codes (0: none).</param>
    /// <param name="firstPause">The first pause.</param>
    /// <param name="longestPause">The longest pause.</param>
    /// <returns>What this code started.</returns>
    public ActivationFailureOutcome RecordActivationFailure(DateTimeOffset moment, int limit, int ceiling, TimeSpan firstPause, TimeSpan longestPause)
    {
        ActivationFailures = ActivationFailures == int.MaxValue ? int.MaxValue : ActivationFailures + 1;
        if (LongActivationCodes)
        {
            return ActivationFailureOutcome.Counted;
        }

        if (ceiling > 0 && ActivationFailures >= ceiling)
        {
            LongActivationCodes = true;
            ActivationPausedUntil = null;
            return ActivationFailureOutcome.LongCodes;
        }

        if (limit <= 0 || ActivationFailures % limit != 0)
        {
            return ActivationFailureOutcome.Counted;
        }

        var paused = Backoff.Doubling(firstPause, (ActivationFailures / limit) - 1, longestPause);
        ActivationPausedUntil = paused >= DateTimeOffset.MaxValue - moment ? DateTimeOffset.MaxValue : moment + paused;
        return ActivationFailureOutcome.Paused;
    }

    /// <summary>
    /// Takes a code check back that <see cref="RecordActivationFailure"/> reserved before the code was compared (review
    /// R1-V01): the code was right, so it does not count, and the pause or the long codes it started end.
    /// </summary>
    /// <param name="outcome">What the reservation started.</param>
    public void ReleaseActivationFailure(ActivationFailureOutcome outcome)
    {
        ActivationFailures = Math.Max(0, ActivationFailures - 1);
        switch (outcome)
        {
            case ActivationFailureOutcome.Paused:
                ActivationPausedUntil = null;
                break;
            case ActivationFailureOutcome.LongCodes:
                LongActivationCodes = false;
                break;
        }
    }

    /// <summary>
    /// Tells whether the account gets no activation codes at a moment.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns><see langword="true"/> during a pause (never after the ceiling: the long codes need none).</returns>
    public bool IsActivationPaused(DateTimeOffset moment) => ActivationPausedUntil > moment;

    /// <summary>
    /// Records that an administrator reset the authenticator: a new one needs the owner's mailbox besides the password
    /// (<see cref="AuthenticatorResetAt"/>). An account that awaits activation proves the mailbox there.
    /// </summary>
    /// <param name="now">The moment of the reset.</param>
    public void RecordAuthenticatorReset(DateTimeOffset now) => AuthenticatorResetAt = AwaitsActivation ? null : now;

    /// <summary>
    /// Ends the wait for a new authenticator after a reset: it is connected, or the account was activated anew.
    /// </summary>
    public void ForgetAuthenticatorReset() => AuthenticatorResetAt = null;

    /// <summary>
    /// Clears the wrong activation codes, the pause and the long codes (a new invitation, a password reset, a completed
    /// activation).
    /// </summary>
    public void ResetActivationFailures()
    {
        ActivationFailures = 0;
        ActivationPausedUntil = null;
        LongActivationCodes = false;
    }
}
