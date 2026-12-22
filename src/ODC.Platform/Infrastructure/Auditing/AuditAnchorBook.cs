namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The anchors of a trail under a key (<see cref="AuditAnchors.Read"/>).
/// </summary>
/// <param name="Checkpoints">The checkpoints from the operator's last acceptance on.</param>
/// <param name="OtherKeys">Whether anchors of the trail under other keys exist.</param>
/// <param name="Any">Whether any anchor of the trail exists (under any key).</param>
/// <param name="Damaged">Where the file cannot be read, if it cannot.</param>
public sealed record AuditAnchorBook(IReadOnlyList<AuditCheckpoint> Checkpoints, bool OtherKeys, bool Any, string? Damaged);
