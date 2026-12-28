using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// How often one person sends documents for signing: every sending notifies the signers, so three budgets keep them from
/// being flooded. The same document (audit OBJ-04: withdrawing and sending it over and over), all the documents of the
/// author together, and the requests to one signer whatever the documents (review R4-C04: each new document had a fresh
/// budget). It is counted where the document is sent, since a draft is saved, sent and withdrawn at the same addresses. Each
/// server counts in its own memory, so it enforces its share of the cabinet's limits (<see cref="RateLimitShare"/>, review
/// RATE-N1).
/// </summary>
/// <param name="settings">The limits.</param>
/// <param name="organizations">How many servers the cabinet runs on.</param>
internal sealed class SubmissionLimits(IOptions<DocumentRateLimitOptions> settings, IOptions<OrganizationOptions> organizations) : IDisposable
{
    /// <summary>
    /// The short window of the limits.
    /// </summary>
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    /// <summary>
    /// The long window of the limits.
    /// </summary>
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    /// <summary>
    /// Makes a sending take from every budget or from none.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The sendings of one document by one person in an hour.
    /// </summary>
    private readonly PartitionedRateLimiter<(Guid Person, Guid Document)> _document
        = Create<(Guid Person, Guid Document)>(() => settings.Value.DocumentSubmissions, organizations, Hour);

    /// <summary>
    /// The sendings of one person, in an hour and in a day.
    /// </summary>
    private readonly PartitionedRateLimiter<Guid>[] _person =
    [
        Create<Guid>(() => settings.Value.Submissions, organizations, Hour),
        Create<Guid>(() => settings.Value.SubmissionsPerDay, organizations, Day),
    ];

    /// <summary>
    /// The requests of one person to one signer, in an hour and in a day.
    /// </summary>
    private readonly PartitionedRateLimiter<(Guid Person, Guid Signer)>[] _signer =
    [
        Create<(Guid Person, Guid Signer)>(() => settings.Value.SignatureRequests, organizations, Hour),
        Create<(Guid Person, Guid Signer)>(() => settings.Value.SignatureRequestsPerDay, organizations, Day),
    ];

    /// <inheritdoc />
    public void Dispose()
    {
        _document.Dispose();
        foreach (var limiter in _person)
        {
            limiter.Dispose();
        }

        foreach (var limiter in _signer)
        {
            limiter.Dispose();
        }
    }

    /// <summary>
    /// Tells whether one more sending of a document would be refused, counting nothing. A save that also sends asks it
    /// before it works on the file — whoever used up a budget has no file scanned or stored — and counts the sending with
    /// <see cref="Count"/> only once the file passed its checks (review R2-D04: a save refused for its file was counted as
    /// a sending, so a few wrong files used up the budget of the document).
    /// </summary>
    /// <param name="person">Who sends it.</param>
    /// <param name="document">The document, or <see langword="null"/> for one being created.</param>
    /// <param name="signers">Everyone on its route (the author asks nothing of themselves).</param>
    /// <returns>Success, or the refusal when too much was sent.</returns>
    public Result Check(Guid person, Guid? document, IEnumerable<Guid> signers)
    {
        ArgumentNullException.ThrowIfNull(signers);
        var asked = signers.Where(id => id != person).Distinct().ToList();
        lock (_gate)
        {
            if (FindRefusal(person, document, asked) is { } refusal)
            {
                return refusal;
            }

            return Result.Success();
        }
    }

    /// <summary>
    /// Counts one more sending of a document. A refused one is counted nowhere.
    /// </summary>
    /// <param name="person">Who sends it.</param>
    /// <param name="document">The document, or <see langword="null"/> for one being created.</param>
    /// <param name="signers">Everyone on its route (the author asks nothing of themselves).</param>
    /// <returns>Success, or the refusal when too much was sent.</returns>
    public Result Count(Guid person, Guid? document, IEnumerable<Guid> signers)
    {
        ArgumentNullException.ThrowIfNull(signers);
        var asked = signers.Where(id => id != person).Distinct().ToList();
        lock (_gate)
        {
            if (FindRefusal(person, document, asked) is { } refusal)
            {
                return refusal;
            }

            if (document is { } again)
            {
                Take(_document, (person, again));
            }

            foreach (var limiter in _person)
            {
                Take(limiter, person);
            }

            foreach (var limiter in _signer)
            {
                foreach (var signer in asked)
                {
                    Take(limiter, (person, signer));
                }
            }

            return Result.Success();
        }
    }

    /// <summary>
    /// Creates the counts of one budget.
    /// </summary>
    /// <typeparam name="TKey">Whose budget it is.</typeparam>
    /// <param name="limit">Reads the limit of the cabinet.</param>
    /// <param name="organizations">How many servers the cabinet runs on.</param>
    /// <param name="window">The window.</param>
    /// <returns>The counts.</returns>
    private static PartitionedRateLimiter<TKey> Create<TKey>(Func<int> limit, IOptions<OrganizationOptions> organizations, TimeSpan window)
        where TKey : notnull
        => PartitionedRateLimiter.Create<TKey, TKey>(
            key => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(limit(), organizations.Value.Servers), Window = window }));

    /// <summary>
    /// Takes one from a budget that has room.
    /// </summary>
    /// <typeparam name="TKey">Whose budget it is.</typeparam>
    /// <param name="limiter">The counts.</param>
    /// <param name="key">Whose budget to take from.</param>
    private static void Take<TKey>(PartitionedRateLimiter<TKey> limiter, TKey key)
        where TKey : notnull
        => limiter.AttemptAcquire(key).Dispose();

    /// <summary>
    /// Tells when a budget that is used up is whole again, taking nothing from it.
    /// </summary>
    /// <typeparam name="TKey">Whose budget it is.</typeparam>
    /// <param name="limiter">The counts.</param>
    /// <param name="key">Whose budget to look at.</param>
    /// <returns>The time to wait, or <see langword="null"/> when it has room.</returns>
    private static TimeSpan? FindWait<TKey>(PartitionedRateLimiter<TKey> limiter, TKey key)
        where TKey : notnull
    {
        using var lease = limiter.AttemptAcquire(key, permitCount: 0);
        if (lease.IsAcquired)
        {
            return null;
        }

        return lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : Hour;
    }

    /// <summary>
    /// The refusal of a sending.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="wait">When to try again.</param>
    /// <returns>The error.</returns>
    private static Error TooMany(string message, TimeSpan wait)
        => new("too_many_requests", message, ErrorType.TooManyRequests) { RetryAfter = wait };

    /// <summary>
    /// Looks for a budget with no room for one more sending.
    /// </summary>
    /// <param name="person">Who sends.</param>
    /// <param name="document">The document, or <see langword="null"/> for one being created.</param>
    /// <param name="asked">The signers asked.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Error? FindRefusal(Guid person, Guid? document, List<Guid> asked)
    {
        if (document is { } again && FindWait(_document, (person, again)) is { } sameDocument)
        {
            return TooMany(Texts.T("Цей документ надто часто надсилали на підпис. Спробуйте пізніше."), sameDocument);
        }

        if (_person.Select(limiter => FindWait(limiter, person)).Max() is { } allDocuments)
        {
            return TooMany(Texts.T("Ви надіслали на підпис забагато документів. Спробуйте пізніше."), allDocuments);
        }

        if (_signer.SelectMany(limiter => asked.Select(signer => FindWait(limiter, (person, signer)))).Max() is { } oneSigner)
        {
            return TooMany(Texts.T("Одному з підписантів Ви надіслали забагато документів на підпис. Спробуйте пізніше."), oneSigner);
        }

        return null;
    }
}
