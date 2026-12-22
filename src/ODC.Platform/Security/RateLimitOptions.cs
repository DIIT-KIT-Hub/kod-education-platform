using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Security;

/// <summary>
/// The rate limits (section <c>RateLimits</c>): how many requests a client or a person may send in a window. The
/// defaults suit one organization's staff behind one address; a large office behind one NAT may need more for
/// <see cref="Account"/> and <see cref="Activation"/>. A refused request answers 429.
/// </summary>
public sealed class RateLimitOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "RateLimits";

    /// <summary>
    /// Gets or sets the POST requests to <c>/api/v1/auth</c> and <c>/api/v1/profile</c> (passwords, codes) per client
    /// address in a minute.
    /// </summary>
    [Range(1, 100_000)]
    public int Account { get; set; } = 20;

    /// <summary>
    /// Gets or sets the API requests per person (or client address before sign-in) in a minute.
    /// </summary>
    [Range(1, 1_000_000)]
    public int Api { get; set; } = 300;

    /// <summary>
    /// Gets or sets the activation requests per client address in ten minutes.
    /// </summary>
    [Range(1, 100_000)]
    public int Activation { get; set; } = 30;

    /// <summary>
    /// Gets or sets the searches for people of other organizations per person in a minute.
    /// </summary>
    [Range(1, 100_000)]
    public int PeopleSearch { get; set; } = 60;

    /// <summary>
    /// Gets or sets the requests to the signing relay (OCSP, TSP, CMP) per person in a minute.
    /// </summary>
    [Range(1, 100_000)]
    public int EuSignProxy { get; set; } = 240;

    /// <summary>
    /// Gets or sets the user imports (a trial run counts as one) per person in an hour: a file of up to 10 000 rows
    /// checks every address and taxpayer number at once, so nobody walks the accounts by importing again and again.
    /// </summary>
    [Range(1, 10_000)]
    public int UserImports { get; set; } = 20;

    /// <summary>
    /// Gets or sets the confirmations of a taxpayer number (a signature of the cabinet's challenge, verified on the
    /// server) per person in an hour: the client confirms once before the first signature, so a few suffice.
    /// </summary>
    [Range(1, 10_000)]
    public int TaxNumberConfirmations { get; set; } = 20;

    /// <summary>
    /// Gets or sets the codes that confirm a changed address of one's own account (review R1-X01) per person in an hour:
    /// each is an e-mail, and the owner needs one or two.
    /// </summary>
    [Range(1, 10_000)]
    public int EmailConfirmations { get; set; } = 5;

    /// <summary>
    /// Gets or sets how many addresses held by accounts of other organizations one administrator may be refused in a day,
    /// typed on the card of a user or in an import (audit finding TEN-05): past it no address is answered for a day, so
    /// nobody walks a list of addresses to learn who has an account.
    /// </summary>
    [Range(1, 100_000)]
    public int ForeignAddresses { get; set; } = 100;
}
