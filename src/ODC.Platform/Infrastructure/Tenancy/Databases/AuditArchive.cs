namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// An archive of audit entries (<see cref="AuditArchives"/>).
/// </summary>
/// <param name="File">The encrypted file, or <see langword="null"/> when no entry was that old.</param>
/// <param name="Count">The number of entries archived and deleted.</param>
/// <param name="Sha256">The SHA-256 of the content (hex), recorded in the archiving entry.</param>
/// <param name="Reused">Whether the archive of a deleted organization's trail was already there with the very same
/// content (a deletion finished again: nothing was written; review R4-V04).</param>
/// <param name="ReplacedDamaged">Whether an archive of a deleted organization's trail that an earlier attempt wrote was
/// there but did not read whole (cut off or damaged on the disk) and was replaced by this export (review R4-W03).</param>
/// <param name="HeldBy">The entry that keeps older ones out of the operator's archive, or <see langword="null"/> when every
/// entry older than its moment went into it (review R5-C07).</param>
public sealed record AuditArchive(string? File, long Count, string? Sha256, bool Reused = false, bool ReplacedDamaged = false, AuditArchiveHold? HeldBy = null);
