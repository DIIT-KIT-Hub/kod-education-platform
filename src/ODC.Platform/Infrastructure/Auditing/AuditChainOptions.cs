using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// How often the server verifies the chains of the audit trails (section <c>Audit</c>, <see cref="AuditCheckpointService"/>).
/// </summary>
public sealed class AuditChainOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Audit";

    /// <summary>
    /// Gets or sets how often every trail's new links are verified and a checkpoint seals its head (copied outside the
    /// database): what an attacker may rewrite unseen is at most this much of the trail's end.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan CheckpointInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets how often every trail is verified whole: every link from its start, every entry against its link, and
    /// no entry outside the chain (a server verifies whole at its first round, then this often).
    /// </summary>
    [Range(typeof(TimeSpan), "01:00:00", "7.00:00:00")]
    public TimeSpan VerificationInterval { get; set; } = TimeSpan.FromDays(1);
}
