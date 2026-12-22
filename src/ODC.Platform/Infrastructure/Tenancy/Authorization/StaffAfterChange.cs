namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// What a person holds in an organization after a change of their positions or individual permissions.
/// </summary>
/// <param name="RoleIds">The roles of all their positions there (empty: no position is left).</param>
/// <param name="Granted">Whether <c>administration.all</c> is granted to them individually, or <see langword="null"/> when
/// the change leaves their individual permissions as they are stored.</param>
/// <param name="Denied">Whether it is denied to them individually, or <see langword="null"/> likewise.</param>
public sealed record StaffAfterChange(IReadOnlyCollection<Guid> RoleIds, bool? Granted = null, bool? Denied = null);
