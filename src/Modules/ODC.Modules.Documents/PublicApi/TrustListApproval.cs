using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// The operator's approval of a held trust list (reviews R3-N01, R3-T06): describes the CA certificates and the
/// providers' servers it brings and, with the tag the operator reviewed, records the approval in the master database
/// with an entry of the platform's audit trail (<see cref="TrustDecisions"/>) and makes the list current. Another server
/// holding the same list takes it as soon as it sees the approval: when it is asked for the held list or at its next
/// refresh.
/// </summary>
/// <param name="store">The trust list store.</param>
/// <param name="decisions">The operator's decisions in the master database.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TrustListApproval(TrustListStore store, TrustDecisions decisions, ILogger<TrustListApproval> logger) : ITrustListApproval
{
    /// <inheritdoc />
    public async Task<PendingTrustListDto?> GetPendingAsync(CancellationToken cancellationToken)
    {
        if (store.Pending is not { } held)
        {
            return null;
        }

        var novelty = await decisions.NoveltyAsync(held, cancellationToken);
        if (novelty.IsEmpty)
        {
            // Approved meanwhile (on another server): nothing of it waits any more.
            var tag = TrustListStore.TagOf(held);
            await store.ReplaceAsync(held, cancellationToken);
            LogTaken(logger, tag);
            return null;
        }

        return Describe(held, novelty);
    }

    /// <inheritdoc />
    public async Task<PendingTrustListDto?> ApproveAsync(string tag, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        if (store.Pending is not { } held || !string.Equals(TrustListStore.TagOf(held), tag.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var novelty = await decisions.NoveltyAsync(held, cancellationToken);
        var described = Describe(held, novelty);
        if (!novelty.IsEmpty)
        {
            var authorities = string.Join("; ", described.Authorities.Select(static a => string.Create(CultureInfo.InvariantCulture, $"{a.Subject} (SHA-256 {a.Fingerprint})")));
            var servers = string.Join(", ", described.Servers);
            await decisions.RecordAsync(
                held,
                novelty,
                string.Create(CultureInfo.InvariantCulture, $"Список довіри {described.Tag}, нові сертифікати надавачів: {(authorities.Length > 0 ? authorities : "—")}; нові сервери надавачів: {(servers.Length > 0 ? servers : "—")}"),
                cancellationToken);
            LogApproved(logger, described.Tag, described.Authorities.Count, described.Servers.Count);

            // The list becomes current only when the master database holds every approval it needs, as every other
            // server will judge it (review R5-V08).
            if (!(await decisions.NoveltyAsync(held, cancellationToken)).IsEmpty)
            {
                throw new InvalidOperationException($"The master database does not hold every approval of the trust list {described.Tag}: it is not made current.");
            }
        }

        await store.ReplaceAsync(held, cancellationToken);
        return described;
    }

    /// <summary>
    /// Logs an approval.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tag">The tag of the list.</param>
    /// <param name="count">The number of new CA certificates.</param>
    /// <param name="servers">The number of new servers.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The operator approved the trust list {Tag} with {Count} new CA certificates and {Servers} new servers of providers")]
    private static partial void LogApproved(ILogger logger, string tag, int count, int servers);

    /// <summary>
    /// Logs a held list taken because the operator approved it elsewhere.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tag">The tag of the list.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The held trust list {Tag} was approved by the operator: it is current now")]
    private static partial void LogTaken(ILogger logger, string tag);

    /// <summary>
    /// Describes a held list: the certificates and servers it brings that are not trusted yet.
    /// </summary>
    /// <param name="held">The held list.</param>
    /// <param name="novelty">What it brings.</param>
    /// <returns>The description.</returns>
    private static PendingTrustListDto Describe(TrustList held, TrustNovelty novelty)
        => new(
            TrustListStore.TagOf(held),
            held.UpdatedAt,
            [.. held.CertificatesWith(novelty.Certificates).Select(static c => new NewAuthorityDto(c.Subject, c.Issuer, TrustList.Fingerprint(c), new DateTimeOffset(c.NotBefore.ToUniversalTime()), new DateTimeOffset(c.NotAfter.ToUniversalTime())))],
            [.. novelty.Hosts.Order(StringComparer.Ordinal)]);
}
