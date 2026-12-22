namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What became of the audit trail a restore replaces (audit finding DB-04, <see cref="RestoredTrails.KeepAsync"/>).
/// </summary>
/// <param name="Archive">The archive of the platform's that keeps it (none: the trail was empty or lost).</param>
/// <param name="LastLink">The number of its last link.</param>
/// <param name="Breaks">What was broken in its chain before the restore, if anything was.</param>
/// <param name="Lost">Why it could not be kept (the operator allowed the restore without it), if it could not.</param>
public sealed record ReplacedTrail(AuditArchive? Archive, long LastLink, string? Breaks, string? Lost);
