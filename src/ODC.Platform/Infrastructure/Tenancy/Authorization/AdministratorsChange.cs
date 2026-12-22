namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// What a change is about to take away, for <see cref="PlatformAdministratorsHold.CheckAsync"/>: only what it names counts
/// as changed, everything else is read from the databases.
/// </summary>
public sealed record AdministratorsChange
{
    /// <summary>
    /// Gets the organization being suspended: nobody administers the platform by a position there any more.
    /// </summary>
    public Guid? SuspendedOrganization { get; init; }

    /// <summary>
    /// Gets the role that loses <c>administration.all</c>.
    /// </summary>
    public Guid? StrippedRole { get; init; }

    /// <summary>
    /// Gets the accounts that cannot sign in after the change: blocked, or left without a password.
    /// </summary>
    public IReadOnlySet<Guid> Barred { get; init; } = new HashSet<Guid>();

    /// <summary>
    /// Gets the organization whose people change (<see cref="People"/>).
    /// </summary>
    public Guid? Organization { get; init; }

    /// <summary>
    /// Gets what the changed people hold in <see cref="Organization"/> after the change.
    /// </summary>
    public IReadOnlyDictionary<Guid, StaffAfterChange> People { get; init; } = new Dictionary<Guid, StaffAfterChange>();
}
