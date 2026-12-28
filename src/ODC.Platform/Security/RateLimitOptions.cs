using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Security;

/// <summary>
/// The rate limits (section <c>RateLimits</c>): how many requests a client or a person may send in a window. The
/// defaults suit one organization's staff behind one address; a large office behind one NAT may need more for
/// <see cref="AnonymousAccount"/>, <see cref="AddressPerSecond"/> and <see cref="Activation"/>. What a limit gives a client
/// address, the wider networks of an IPv6 one get some times over (<see cref="ClientAddress.WiderNetworks"/>). A refused
/// request answers 429 with <c>Retry-After</c>. What only one module limits it keeps in options of its own, bound to the same
/// section. The settings name the limits of the whole cabinet; once they are read, the ones over time hold this server's
/// share of them (<see cref="ShareAmong"/>).
/// </summary>
public sealed class RateLimitOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "RateLimits";

    /// <summary>
    /// The window of <see cref="Activation"/>, for a client and for the wider networks of an IPv6 one.
    /// </summary>
    public static readonly TimeSpan ActivationWindow = TimeSpan.FromMinutes(10);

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
    /// Gets or sets the renewals of sign-ins bound to their devices (<c>POST /api/v1/auth/session/renewal</c>) that carry
    /// no refresh cookie of the cabinet, per client address in a minute. A renewal with such a cookie is counted for that
    /// cookie at its address instead (<see cref="Account"/> a minute each), so neither a neighbour behind the same address nor
    /// whoever holds an old copy of the cookie elsewhere uses up the renewals of the person's browser (reviews R1-D03, R1-D04,
    /// R4-D03); a browser sends one without it at most once, after its sign-in ended.
    /// </summary>
    [Range(1, 100_000)]
    public int AnonymousRenewals { get; set; } = 120;

    /// <summary>
    /// Gets or sets the API requests per person (or client address before sign-in) in a minute: all of them at once at most,
    /// brought back a twelfth every five seconds. Fifty documents signed one after another in one window send about 800
    /// within some minutes, the messages to the providers among them.
    /// </summary>
    [Range(1, 1_000_000)]
    public int Api { get; set; } = 400;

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
    /// Gets or sets the activation requests per client address in ten minutes (<see cref="ActivationWindow"/>).
    /// </summary>
    [Range(1, 100_000)]
    public int Activation { get; set; } = 30;

    /// <summary>
    /// Gets or sets the searches for people of other organizations per person in a minute.
    /// </summary>
    [Range(1, 100_000)]
    public int PeopleSearch { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many addresses held by accounts of other organizations one administrator may be refused in a day,
    /// typed on the card of a user, in an import or in their own profile (audit finding TEN-05, review SF-1): past it no
    /// address is answered for a day, so nobody walks a list of addresses to learn who has an account.
    /// </summary>
    [Range(1, 100_000)]
    public int ForeignAddresses { get; set; } = 100;

    /// <summary>
    /// Turns the cabinet's limits over time into one server's share of them (<see cref="RateLimitShare"/>). The requests
    /// under way at once (<see cref="ApiAtOnce"/>) and the open connections (<see cref="LiveConnections"/>) stay whole, and
    /// so do the refused addresses (<see cref="ForeignAddresses"/>): the master database counts them for every server.
    /// </summary>
    /// <param name="servers">The servers of the cabinet.</param>
    public void ShareAmong(int servers)
    {
        AddressPerSecond = RateLimitShare.Of(AddressPerSecond, servers);
        AddressBurst = RateLimitShare.Of(AddressBurst, servers);
        Account = RateLimitShare.Of(Account, servers);
        AnonymousAccount = RateLimitShare.Of(AnonymousAccount, servers);
        AnonymousRenewals = RateLimitShare.Of(AnonymousRenewals, servers);
        Api = RateLimitShare.Of(Api, servers);
        ExpensiveReads = RateLimitShare.Of(ExpensiveReads, servers);
        Media = RateLimitShare.Of(Media, servers);
        Activation = RateLimitShare.Of(Activation, servers);
        PeopleSearch = RateLimitShare.Of(PeopleSearch, servers);
    }
}
