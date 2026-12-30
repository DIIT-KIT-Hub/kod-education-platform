using System.Collections.Frozen;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Which database every entity lives in: the master database (<see cref="MasterDbContext"/>: accounts, sign-in, the
/// catalogs every organization shares, requests to the platform support) or the database of an organization
/// (<see cref="OrganizationDbContext"/>: its structure, people, documents, chats, notifications). The platform lists
/// its own entities, every module its own (<see cref="IModule.Data"/>). Each context applies only the configurations of
/// its own entities; the architecture tests check that every entity is placed.
/// </summary>
/// <remarks>
/// The audit trail is in both: what an organization does is audited in its own database, the sign-in and the platform in
/// the master database. Every organization has a database of its own (the registry: <see cref="Organization"/>).
/// </remarks>
public static class DataPlacement
{
    /// <summary>
    /// Gets the platform's entities of the master database.
    /// </summary>
    public static FrozenSet<Type> PlatformMaster { get; } = FrozenSet.Create(
        typeof(User),
        typeof(IdentityUserClaim<Guid>),
        typeof(IdentityUserLogin<Guid>),
        typeof(IdentityUserToken<Guid>),
        typeof(Passkey),
        typeof(Role),
        typeof(RolePermission),
        typeof(UnitType),
        typeof(MediaFile),
        typeof(AuditEntry),
        typeof(AuditLink),
        typeof(AuditCheckpoint),
        typeof(QuarantinedAuditLink),
        typeof(RefreshTokenFamily),
        typeof(TwoFactorRedemption),
        typeof(SignInGuard),
        typeof(DataProtectionKey),
        typeof(Organization),
        typeof(Membership),
        typeof(Participation),
        typeof(PlatformSecret),
        typeof(BackupRun),
        typeof(MaintenanceWindow),
        typeof(OutboxEmail),
        typeof(MemberRepair),
        typeof(OutboxMessage),
        typeof(InboxMessage),
        typeof(StorageReservation),
        typeof(StorageSweepCursor));

    /// <summary>
    /// Gets the platform's entities of every organization's database.
    /// </summary>
    public static FrozenSet<Type> PlatformOrganization { get; } = FrozenSet.Create(
        typeof(Member),
        typeof(StaffPosition),
        typeof(UserPermissionOverride),
        typeof(OrganizationUnit),
        typeof(AuditEntry),
        typeof(AuditLink),
        typeof(AuditCheckpoint),
        typeof(QuarantinedAuditLink),
        typeof(OutboxMessage),
        typeof(InboxMessage),
        typeof(StorageReservation),
        typeof(StorageSweepCursor),
        typeof(BackgroundJob));

    /// <summary>
    /// Gets the platform's entities of the master database whose rows the requests only read and add: the audit trail with its
    /// chain, the Data Protection key ring and the platform's secrets.
    /// </summary>
    public static FrozenSet<Type> PlatformAppendOnly { get; } = FrozenSet.Create(
        typeof(AuditEntry),
        typeof(AuditLink),
        typeof(AuditCheckpoint),
        typeof(QuarantinedAuditLink),
        typeof(DataProtectionKey),
        typeof(PlatformSecret));

    /// <summary>
    /// Gets the platform's entities of an organization's database whose rows are somebody's work: its people and its trail.
    /// </summary>
    public static FrozenSet<Type> PlatformWork { get; } = FrozenSet.Create(
        typeof(Member),
        typeof(AuditEntry));

    /// <summary>
    /// Gets the entities of the master database: the platform's and the modules'.
    /// </summary>
    public static FrozenSet<Type> Master => field ??= [.. PlatformMaster.Concat(ModuleCatalog.All.SelectMany(static m => m.Data.Master))];

    /// <summary>
    /// Gets the entities of every organization's database: the platform's and the modules'.
    /// </summary>
    public static FrozenSet<Type> Organization => field ??= [.. PlatformOrganization.Concat(ModuleCatalog.All.SelectMany(static m => m.Data.Organization))];

    /// <summary>
    /// Gets the entities of the master database whose rows the requests only read and add: the platform's and the modules'
    /// (<see cref="ModuleData.AppendOnly"/>).
    /// </summary>
    public static FrozenSet<Type> AppendOnly => field ??= [.. PlatformAppendOnly.Concat(ModuleCatalog.All.SelectMany(static m => m.Data.AppendOnly))];

    /// <summary>
    /// Gets the entities of an organization's database whose rows are somebody's work: the platform's and the modules'
    /// (<see cref="ModuleData.Work"/>).
    /// </summary>
    public static FrozenSet<Type> Work => field ??= [.. PlatformWork.Concat(ModuleCatalog.All.SelectMany(static m => m.Data.Work))];

    /// <summary>
    /// Whether a configuration class configures only entities of a database (a class may configure several entities).
    /// </summary>
    /// <param name="configuration">The configuration class.</param>
    /// <param name="entities">The entities of the database.</param>
    /// <returns>Whether to apply it.</returns>
    public static bool Configures(Type configuration, IReadOnlySet<Type> entities)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(entities);
        var configured = ConfiguredEntities(configuration).ToList();
        return configured.Count > 0 && configured.TrueForAll(entities.Contains);
    }

    /// <summary>
    /// The entities a configuration class configures.
    /// </summary>
    /// <param name="configuration">The configuration class.</param>
    /// <returns>The entity types.</returns>
    public static IEnumerable<Type> ConfiguredEntities(Type configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.GetInterfaces()
            .Where(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Microsoft.EntityFrameworkCore.IEntityTypeConfiguration<>))
            .Select(static i => i.GetGenericArguments()[0]);
    }
}
