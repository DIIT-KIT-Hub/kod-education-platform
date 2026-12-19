namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// What <see cref="AccountSaves.EnsureSignInStandsAsync"/> keeps locked until the end of the transaction it runs in.
/// </summary>
public enum SignInLock
{
    /// <summary>
    /// Nothing: the change fails on the account's concurrency stamp when the account changes after the question, and the
    /// transaction may last long (an import), so a token of the browser must not wait for it.
    /// </summary>
    None,

    /// <summary>
    /// The refresh token family of the sign-in: a sign-out waits for the change, and so does another change of the same
    /// browser. The account is held by its concurrency stamp. The family is always locked first, before the activation's
    /// lock of an address and before the account.
    /// </summary>
    Family,

    /// <summary>
    /// The family and the account: for a change made by one statement without the concurrency stamp the request read (the
    /// confirmation of an address or of a taxpayer number), so an end of the sessions comes before the question or after
    /// the change.
    /// </summary>
    FamilyAndAccount,
}
