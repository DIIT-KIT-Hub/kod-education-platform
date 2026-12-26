namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// What whoever writes the copies of an account knows of its row in the queue (<see cref="MemberRepair"/>).
/// </summary>
/// <param name="Id">The row.</param>
/// <param name="UserId">The account.</param>
/// <param name="OrganizationId">The organization, or <see langword="null"/> for every one of the account.</param>
/// <param name="Revision">The revision of the row then.</param>
/// <param name="LeasedUntil">The lease of a claimed row; <see langword="null"/> for the request that wrote the row.</param>
public sealed record MemberRepairTicket(Guid Id, Guid UserId, Guid? OrganizationId, long Revision, DateTimeOffset? LeasedUntil = null);
