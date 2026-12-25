using ODC.Modules.Documents.CaseFiles.Preservation.Options;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// When an evidence record is renewed.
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
}
