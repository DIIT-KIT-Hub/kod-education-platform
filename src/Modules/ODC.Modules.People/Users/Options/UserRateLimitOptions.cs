using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.People.Users.Options;

/// <summary>
/// The rate limits of the user administration, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class UserRateLimitOptions
{
    /// <summary>
    /// Gets or sets the user imports (a trial run counts as one) per person in an hour: a file of up to 10 000 rows
    /// checks every address and taxpayer number at once, so nobody walks the accounts by importing again and again.
    /// </summary>
    [Range(1, 10_000)]
    public int UserImports { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many addresses held by accounts of other organizations one administrator may be refused in a day,
    /// typed on the card of a user or in an import (audit finding TEN-05): past it no address is answered for a day, so
    /// nobody walks a list of addresses to learn who has an account.
    /// </summary>
    [Range(1, 100_000)]
    public int ForeignAddresses { get; set; } = 100;
}
