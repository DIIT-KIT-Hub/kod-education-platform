using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// When an evidence record is renewed, and which renewals are late.
/// </summary>
internal static class EvidenceSchedule
{
    /// <summary>
    /// The moment of the next renewal: <see cref="PreservationOptions.RenewAfterDays"/> after the stamp, or
    /// <see cref="PreservationOptions.RenewBeforeDays"/> before the end of the authority's certificate, whichever comes first.
    /// Of a certificate that ends sooner than that, half of the time it has left, so a record is not renewed in every round.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="stampedAt">The time of the stamp.</param>
    /// <param name="validUntil">The end of the authority's certificate.</param>
    /// <returns>The moment.</returns>
    public static DateTimeOffset RenewAt(PreservationOptions options, DateTimeOffset stampedAt, DateTimeOffset validUntil)
    {
        ArgumentNullException.ThrowIfNull(options);
        var byAge = stampedAt.AddDays(options.RenewAfterDays);
        var byEnd = validUntil.AddDays(-options.RenewBeforeDays);
        var halfway = stampedAt + ((validUntil - stampedAt) / 2);
        var before = byEnd > halfway ? byEnd : halfway;
        return byAge < before ? byAge : before;
    }

    /// <summary>
    /// Counts the records of an organization whose renewal is later than <see cref="PreservationOptions.OverdueAfterDays"/>.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="options">The settings.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    public static Task<int> CountOverdueAsync(OrganizationDbContext db, PreservationOptions options, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(options);
        var before = now.AddDays(-options.OverdueAfterDays);
        var evidence = db.CaseEvidence;
        return db.CaseFiles.CountAsync(
            c => (c.State == CaseFileState.Closed || c.State == CaseFileState.Transferred) && evidence.Any(e => e.CaseFileId == c.Id && e.RenewAt < before),
            cancellationToken);
    }
}
