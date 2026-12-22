using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Security;

/// <summary>
/// The rate limits (section <c>RateLimits</c>): how many requests a client or a person may send in a window. The
/// defaults suit one organization's staff behind one address; a large office behind one NAT may need more for
/// <see cref="AnonymousAccount"/>, <see cref="AddressPerSecond"/> and <see cref="Activation"/>. What a limit gives a client
/// address, the wider networks of an IPv6 one get some times over (<see cref="ClientAddress.WiderNetworks"/>). A refused
/// request answers 429 with <c>Retry-After</c>.
/// </summary>
public sealed class RateLimitOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "RateLimits";

    /// <summary>
    /// Gets or sets all the requests of one client address in a second, whatever they ask for but the client's own files:
    /// counted before the sign-in is read (audit RATE-03), so a flood reaches no database. Generous, since an office may
    /// share one address; a person's own limits are below.
    /// </summary>
    [Range(1, 1_000_000)]
    public int AddressPerSecond { get; set; } = 100;

    /// <summary>
    /// Gets or sets the requests one client address may send at once after a quiet time (<see cref="AddressPerSecond"/>
    /// brings them back).
    /// </summary>
    [Range(1, 1_000_000)]
    public int AddressBurst { get; set; } = 2000;

    /// <summary>
    /// Gets or sets the POST requests to <c>/api/v1/auth</c> and <c>/api/v1/profile</c> (passwords, codes) of one signed-in
    /// person in a minute. Signing out is not among them.
    /// </summary>
    [Range(1, 100_000)]
    public int Account { get; set; } = 20;

    /// <summary>
    /// Gets or sets the requests of one step of the sign-in (the password, the second factor, a passkey, the activation) per
    /// client address in a minute, before anybody is signed in. It only stops a flood: guessing is stopped by the waits of a
    /// source and the locks of an address, which count far fewer, so a neighbour behind the same address cannot use up the
    /// sign-in of the office (audit RATE-08).
    /// </summary>
    [Range(1, 100_000)]
    public int AnonymousAccount { get; set; } = 120;

    /// <summary>
    /// Gets or sets the API requests per person (or client address before sign-in) in a minute: all of them at once at most,
    /// brought back a twelfth every five seconds.
    /// </summary>
    [Range(1, 1_000_000)]
    public int Api { get; set; } = 300;

    /// <summary>
    /// Gets or sets the API requests of one person under way at the same time (audit RATE-04); the next ones, up to five times
    /// as many, wait for their turn, so the pages a browser opens together only load one after another. Downloads and the live
    /// connection are not counted.
    /// </summary>
    [Range(1, 10_000)]
    public int ApiAtOnce { get; set; } = 20;

    /// <summary>
    /// Gets or sets the reads that cost the most — the exports of people, the audit log, the search by a taxpayer number —
    /// per person in a minute (<see cref="RateLimitPolicies.ExpensiveReads"/>); two of them run at the same time.
    /// </summary>
    [Range(1, 100_000)]
    public int ExpensiveReads { get; set; } = 60;

    /// <summary>
    /// Gets or sets the images (<c>/media</c>) per person in a minute; the browser keeps those it has.
    /// </summary>
    [Range(1, 1_000_000)]
    public int Media { get; set; } = 1200;

    /// <summary>
    /// Gets or sets the live connections (SignalR: one for each open page) of one person on one server (audit RATE-07).
    /// </summary>
    [Range(1, 10_000)]
    public int LiveConnections { get; set; } = 10;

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

    /// <summary>
    /// Gets or sets the comments and replies under the news per person in a minute (audit RATE-05).
    /// </summary>
    [Range(1, 10_000)]
    public int NewsComments { get; set; } = 10;

    /// <summary>
    /// Gets or sets the comments and replies under the news per person in a day.
    /// </summary>
    [Range(1, 100_000)]
    public int NewsCommentsPerDay { get; set; } = 200;

    /// <summary>
    /// Gets or sets the reactions to the news and their comments per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int NewsReactions { get; set; } = 60;

    /// <summary>
    /// Gets or sets the new requests to the support per person in an hour: every one is an e-mail to every handler (audit
    /// RATE-10).
    /// </summary>
    [Range(1, 10_000)]
    public int Tickets { get; set; } = 10;

    /// <summary>
    /// Gets or sets the new requests to the support per person in a day.
    /// </summary>
    [Range(1, 100_000)]
    public int TicketsPerDay { get; set; } = 30;

    /// <summary>
    /// Gets or sets the messages in the requests to the support per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int TicketMessages { get; set; } = 20;

    /// <summary>
    /// Gets or sets the messages to chats (a forward counts as one) per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int ChatMessages { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many times an hour one person sends the same document for signing again: every time its signers are
    /// notified anew (audit OBJ-04).
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentSubmissions { get; set; } = 5;
}
