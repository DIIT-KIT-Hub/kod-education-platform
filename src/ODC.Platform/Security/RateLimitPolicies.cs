namespace ODC.Platform.Security;

/// <summary>
/// The names of the rate limit policies: an action names its policy (<c>[EnableRateLimiting]</c>), and the module of the
/// action (the host for <see cref="PeopleSearch"/> and <see cref="ExpensiveReads"/>) registers it under the same name with the limits of the settings.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>
    /// The requests for an activation code: at most <see cref="RateLimitOptions.Activation"/> per client address in ten
    /// minutes.
    /// </summary>
    public const string Activation = "activation";

    /// <summary>
    /// The codes that confirm a changed address: one person asks for at most
    /// <see cref="RateLimitOptions.EmailConfirmations"/> an hour, since every one is an e-mail.
    /// </summary>
    public const string EmailConfirmations = "email-confirmations";

    /// <summary>
    /// The messages of the signing relay: at most <see cref="RateLimitOptions.EuSignProxy"/> per person in a minute.
    /// </summary>
    public const string EuSignProxy = "eusign-proxy";

    /// <summary>
    /// The reads that cost the most (exports, the audit log): at most <see cref="RateLimitOptions.ExpensiveReads"/> per person
    /// in a minute, two at the same time.
    /// </summary>
    public const string ExpensiveReads = "expensive-reads";

    /// <summary>
    /// The people pickers that reach other organizations: at most <see cref="RateLimitOptions.PeopleSearch"/> searches per
    /// person in a minute.
    /// </summary>
    public const string PeopleSearch = "people-search";

    /// <summary>
    /// The files the signing tool keeps: one person has at most <c>Signing:SignedFiles:ConcurrentSavesPerPerson</c> saves
    /// under way.
    /// </summary>
    public const string SignedFiles = "signed-files";

    /// <summary>
    /// The signatures of documents: one person has one signature under way (more answer 429 before their upload is
    /// read).
    /// </summary>
    public const string DocumentSignatures = "document-signatures";

    /// <summary>
    /// The confirmations of a taxpayer number: one person confirms at most
    /// <see cref="RateLimitOptions.TaxNumberConfirmations"/> times an hour, since every attempt verifies a signature on the
    /// server.
    /// </summary>
    public const string TaxNumberConfirmations = "tax-number-confirmations";

    /// <summary>
    /// The import of people: one person imports (or tries a file) at most <see cref="RateLimitOptions.UserImports"/> times
    /// an hour (review R2-Q01).
    /// </summary>
    public const string UserImports = "user-imports";
}
