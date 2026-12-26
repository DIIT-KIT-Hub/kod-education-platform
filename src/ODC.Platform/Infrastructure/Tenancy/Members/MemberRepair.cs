using ODC.SharedKernel.Auditing;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// A copy of an account's profile that waits to be written to the organizations' databases (the master's
/// <c>member_repairs</c>, a queue): in every organization of the account, or in the one that did not take it. It names no
/// reason: whatever it was (a sign-in, a change of the profile, a database that was down), what is written is the
/// account's profile as it is by then, so an account has one row per place however often it changes. Written with raw
/// SQL by <see cref="MemberRepairs"/>: keep the column names.
/// </summary>
[AuditIgnore]
public sealed class MemberRepair
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MemberRepair"/> class.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="userId">The account.</param>
    /// <param name="organizationId">The organization, or <see langword="null"/> for every one of the account.</param>
    /// <param name="revision">How many times the row was asked for.</param>
    /// <param name="attempts">How many times in a row writing it failed.</param>
    /// <param name="nextAttemptAt">When it is due.</param>
    /// <param name="leasedUntil">Until when a process holds it.</param>
    /// <param name="createdAt">When it was first asked for.</param>
    public MemberRepair(Guid id, Guid userId, Guid? organizationId, long revision, int attempts, DateTimeOffset nextAttemptAt, DateTimeOffset? leasedUntil, DateTimeOffset createdAt)
    {
        Id = id;
        UserId = userId;
        OrganizationId = organizationId;
        Revision = revision;
        Attempts = attempts;
        NextAttemptAt = nextAttemptAt;
        LeasedUntil = leasedUntil;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the organization whose copy is due, or <see langword="null"/> for every organization of the account.
    /// </summary>
    public Guid? OrganizationId { get; private set; }

    /// <summary>
    /// Gets the number that grows whenever the account asks for its copies again: a row is removed only while it still
    /// has the revision whoever wrote the copies knew, so a change made meanwhile is never lost.
    /// </summary>
    public long Revision { get; private set; }

    /// <summary>
    /// Gets how many times writing the copy failed.
    /// </summary>
    public int Attempts { get; private set; }

    /// <summary>
    /// Gets when the copy is due.
    /// </summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>
    /// Gets until when a process holds the row (a crash gives it back then).
    /// </summary>
    public DateTimeOffset? LeasedUntil { get; private set; }

    /// <summary>
    /// Gets when the copy was first asked for.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }
}
