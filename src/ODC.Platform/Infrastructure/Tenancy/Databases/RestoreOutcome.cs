namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a restore of an organization did.
/// </summary>
/// <param name="Backup">The manifest of the backup restored.</param>
/// <param name="Replaced">What became of the audit trail it replaced.</param>
/// <param name="TrailProblems">Why the chain of the restored trail does not go on by itself: the operator verifies and
/// accepts it (<c>audit-verify accept</c>) once it is explained. <see langword="null"/>: it does.</param>
/// <param name="EarlierKey">Whether the backup was encrypted with a key of the files the organization no longer uses.</param>
/// <param name="UnreadableFiles">The files of the backup no key opens (restored as they were).</param>
/// <param name="ErasedAgain">How many copies of accounts erased since the backup held the person's data and were erased
/// again (review R5-C03).</param>
public sealed record RestoreOutcome(BackupManifest Backup, ReplacedTrail Replaced, string? TrailProblems, bool EarlierKey, IReadOnlyList<string> UnreadableFiles, int ErasedAgain);
