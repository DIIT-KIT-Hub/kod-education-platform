using System.Globalization;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The operator's approval of a held trust list (review R3-N01): describes the CA certificates it brings and, with the
/// tag the operator reviewed, makes it current and writes the approval into the platform's audit trail.
/// </summary>
/// <param name="store">The trust list store.</param>
/// <param name="scopes">Creates the scope of the audit entry (this service is a singleton: the readiness check asks it).</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TrustListApproval(TrustListStore store, IServiceScopeFactory scopes, ILogger<TrustListApproval> logger) : ITrustListApproval
{
    /// <summary>
    /// Who approves: the operator at the server's console.
    /// </summary>
    private const string Operator = "operator";

    /// <inheritdoc />
    public PendingTrustList? GetPending() => store.Pending is { } held ? Describe(held) : null;

    /// <inheritdoc />
    public async Task<PendingTrustList?> ApproveAsync(string tag, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        if (store.Pending is not { } held || !string.Equals(TrustListStore.TagOf(held), tag.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var described = Describe(held);
        if (await store.ApproveAsync(tag, cancellationToken) is null)
        {
            return null;
        }

        var details = string.Join("; ", described.Authorities.Select(static a => string.Create(CultureInfo.InvariantCulture, $"{a.Subject} (SHA-256 {a.Fingerprint})")));
        LogApproved(logger, described.Tag, described.Authorities.Count);
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuditLogger>().WriteAsync(
            AuditActions.TrustListApproved,
            null,
            Operator,
            string.Create(CultureInfo.InvariantCulture, $"Список довіри {described.Tag}, нові сертифікати ЦСК: {details}"),
            cancellationToken);
        return described;
    }

    /// <summary>
    /// Logs an approval.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tag">The tag of the list.</param>
    /// <param name="count">The number of new CA certificates.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The operator approved the trust list {Tag} with {Count} new CA certificates")]
    private static partial void LogApproved(ILogger logger, string tag, int count);

    /// <summary>
    /// Describes a held list: the certificates it brings that are not trusted yet.
    /// </summary>
    /// <param name="held">The held list.</param>
    /// <returns>The description.</returns>
    private PendingTrustList Describe(TrustList held)
        => new(
            TrustListStore.TagOf(held),
            held.UpdatedAt,
            [.. held.CertificatesWith(store.Unknown(held)).Select(static c => new NewAuthority(c.Subject, c.Issuer, TrustList.Fingerprint(c), c.NotBefore.ToUniversalTime(), c.NotAfter.ToUniversalTime()))]);
}
