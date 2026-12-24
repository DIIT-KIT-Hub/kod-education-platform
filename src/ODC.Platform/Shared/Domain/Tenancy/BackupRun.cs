using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Shared.Domain.Tenancy;

/// <summary>
/// One backup of the platform or of an organization: when it was made, how it ended and whether it was read back (the
/// master's <c>backup_runs</c>). The row describes the backup, it is not needed to restore it: the folder holds all of it.
/// The organization is no foreign key: what was backed up stays known after the organization was deleted.
/// </summary>
[AuditIgnore]
public sealed class BackupRun : Entity
{
    /// <summary>
    /// The longest name of a backup folder.
    /// </summary>
    public const int FolderMaxLength = 128;

    /// <summary>
    /// The longest text of a problem.
    /// </summary>
    public const int ProblemMaxLength = Organization.DeletionErrorMaxLength;

    /// <summary>
    /// Initializes a new instance of the <see cref="BackupRun"/> class.
    /// </summary>
    /// <param name="organizationId">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="code">The organization's code now, or <c>platform</c>.</param>
    /// <param name="trigger">Who began it.</param>
    /// <param name="requestedById">The administrator who asked for it, if one did.</param>
    /// <param name="now">The moment.</param>
    public BackupRun(Guid? organizationId, string code, BackupTrigger trigger, Guid? requestedById, DateTimeOffset now)
    {
        OrganizationId = organizationId;
        Code = code;
        Trigger = trigger;
        RequestedById = requestedById;
        StartedAt = now;
        Outcome = BackupOutcome.Queued;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BackupRun"/> class for EF Core.
    /// </summary>
    private BackupRun()
    {
    }

    /// <summary>
    /// Gets the organization, or <see langword="null"/> for the platform.
    /// </summary>
    public Guid? OrganizationId { get; private set; }

    /// <summary>
    /// Gets the organization's code at that time, or <c>platform</c>.
    /// </summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>
    /// Gets who began it.
    /// </summary>
    public BackupTrigger Trigger { get; private set; }

    /// <summary>
    /// Gets the administrator who asked for it.
    /// </summary>
    public Guid? RequestedById { get; private set; }

    /// <summary>
    /// Gets when it began; while it is queued, when it was asked for.
    /// </summary>
    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>
    /// Gets when it ended.
    /// </summary>
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>
    /// Gets how far it got.
    /// </summary>
    public BackupOutcome Outcome { get; private set; }

    /// <summary>
    /// Gets the name of the backup's folder in <c>Organizations:BackupRoot</c>.
    /// </summary>
    public string? Folder { get; private set; }

    /// <summary>
    /// Gets the size of the folder's files in bytes.
    /// </summary>
    public long? SizeBytes { get; private set; }

    /// <summary>
    /// Gets when the whole backup was read back and found whole; <see langword="null"/> when nobody read it.
    /// </summary>
    public DateTimeOffset? VerifiedAt { get; private set; }

    /// <summary>
    /// Gets why it failed, or what is wrong with a backup that was made (files no key opens).
    /// </summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// Begins the work.
    /// </summary>
    /// <param name="now">The moment.</param>
    public void Begin(DateTimeOffset now)
    {
        StartedAt = now;
        Outcome = BackupOutcome.Running;
    }

    /// <summary>
    /// Records a backup that was made.
    /// </summary>
    /// <param name="folder">The folder's name.</param>
    /// <param name="sizeBytes">Its size.</param>
    /// <param name="verifiedAt">When it was read back, if it was.</param>
    /// <param name="problem">What is wrong with it all the same.</param>
    /// <param name="now">The moment.</param>
    public void Succeed(string folder, long sizeBytes, DateTimeOffset? verifiedAt, string? problem, DateTimeOffset now)
    {
        Folder = folder;
        SizeBytes = sizeBytes;
        VerifiedAt = verifiedAt;
        Problem = problem;
        FinishedAt = now;
        Outcome = BackupOutcome.Succeeded;
    }

    /// <summary>
    /// Records a failure.
    /// </summary>
    /// <param name="problem">Why, without secrets.</param>
    /// <param name="folder">The folder, when one was made and does not read.</param>
    /// <param name="sizeBytes">Its size.</param>
    /// <param name="now">The moment.</param>
    public void Fail(string problem, string? folder, long? sizeBytes, DateTimeOffset now)
    {
        Problem = problem;
        Folder = folder;
        SizeBytes = sizeBytes;
        FinishedAt = now;
        Outcome = BackupOutcome.Failed;
    }

    /// <summary>
    /// Records that the server or the command stopped before the end.
    /// </summary>
    /// <param name="folder">The folder, when one was made already.</param>
    /// <param name="now">The moment.</param>
    public void Interrupt(string? folder, DateTimeOffset now)
    {
        Folder = folder;
        FinishedAt = now;
        Outcome = BackupOutcome.Interrupted;
    }
}
