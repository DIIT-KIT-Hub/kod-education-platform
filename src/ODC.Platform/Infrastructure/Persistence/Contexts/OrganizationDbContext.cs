using Microsoft.EntityFrameworkCore;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// The database of an organization (PostgreSQL): its structure, its members (copies of the accounts' profiles) with
/// their positions and individual permissions, documents and signatures, news with discussions, chats, notifications
/// and the organization's audit trail. Accounts and the shared catalogs live in the master database
/// (<see cref="MasterDbContext"/>; see <see cref="DataPlacement"/>), so this context never joins them.
/// </summary>
/// <remarks>Until there is a database per organization (phase 3) every organization shares one.</remarks>
/// <param name="options">The context options.</param>
public sealed class OrganizationDbContext(DbContextOptions<OrganizationDbContext> options) : DbContext(options), IDomainEventSource
{
    /// <summary>
    /// Gets the people the organization knows (copies of the accounts' profiles).
    /// </summary>
    public DbSet<Member> Members => Set<Member>();

    /// <summary>
    /// Gets the positions held by members.
    /// </summary>
    public DbSet<StaffPosition> StaffPositions => Set<StaffPosition>();

    /// <summary>
    /// Gets the individual permission adjustments.
    /// </summary>
    public DbSet<UserPermissionOverride> UserPermissionOverrides => Set<UserPermissionOverride>();

    /// <summary>
    /// Gets the organization units.
    /// </summary>
    public DbSet<OrganizationUnit> OrganizationUnits => Set<OrganizationUnit>();

    /// <summary>
    /// Gets the organization's audit trail.
    /// </summary>
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>
    /// Stops tracking every loaded entity and discards their pending changes (e.g. to reload after a concurrency conflict).
    /// </summary>
    public void DiscardChanges() => ChangeTracker.Clear();

    /// <summary>
    /// Takes the domain events of the tracked entities (delivered by the request pipeline after the request succeeded).
    /// </summary>
    /// <returns>The events.</returns>
    public IReadOnlyList<IDomainEvent> TakeDomainEvents()
        => [.. ChangeTracker.Entries<Entity>().SelectMany(static e => e.Entity.TakeDomainEvents())];

    /// <summary>
    /// Runs <paramref name="operation"/> inside a database transaction using the configured execution strategy.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation to run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The operation result.</returns>
    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
        => ModelRules.InTransactionAsync(this, operation, cancellationToken);

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ModelRules.ApplyConfigurations(modelBuilder, DataPlacement.Organization);
        ModelRules.KeysAssignedByDomain(modelBuilder, typeof(Member), typeof(StaffPosition), typeof(UserPermissionOverride));
    }

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        => ModelRules.EnumsAsStrings(configurationBuilder);
}
