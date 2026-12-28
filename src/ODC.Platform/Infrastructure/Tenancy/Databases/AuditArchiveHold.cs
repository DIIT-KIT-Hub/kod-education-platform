namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What keeps older entries of a trail out of an archive (review R5-C07): an archive takes the beginning of the chain up to
/// the first entry that is not older than its moment, so one with a later date — a clock that was wrong, a row somebody
/// inserted — keeps every entry linked after it, however old, until an archive's moment is past that date.
/// </summary>
/// <param name="Entry">The entry's identifier.</param>
/// <param name="OccurredAt">When it says it happened.</param>
/// <param name="Sequence">The number of its link.</param>
/// <param name="Kept">How many entries older than the archive's moment stand after it and stay in the trail.</param>
public sealed record AuditArchiveHold(Guid Entry, DateTimeOffset OccurredAt, long Sequence, long Kept);
