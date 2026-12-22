using ODC.Platform.Shared.Domain.Organization;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Domain.Tenancy;

/// <summary>
/// An organization of the cabinet in the registry of the master database: where its own database is, its state, the
/// version of its schema and its secrets (the passwords of its PostgreSQL roles and the key of its files, both encrypted
/// with Data Protection, so the master database alone opens nothing). The organization's structure, people and work
/// live in that database; its root unit there has the same <see cref="Id"/>.
/// </summary>
public sealed class Organization : IAuditable
{
    /// <summary>
    /// Maximum length of <see cref="DatabaseName"/>: PostgreSQL identifiers have 63 characters, and the names of the
    /// database's roles add <c>_owner</c>.
    /// </summary>
    public const int DatabaseNameMaxLength = 57;

    /// <summary>
    /// Maximum length of <see cref="SchemaVersion"/> (an EF Core migration identifier).
    /// </summary>
    public const int SchemaVersionMaxLength = 150;

    /// <summary>
    /// Maximum length of <see cref="DeletionError"/>.
    /// </summary>
    public const int DeletionErrorMaxLength = 500;

    /// <summary>
    /// Maximum length of <see cref="DeletionTicket"/>.
    /// </summary>
    public const int DeletionTicketMaxLength = 1024;

    /// <summary>
    /// Initializes a new instance of the <see cref="Organization"/> class (an active organization).
    /// </summary>
    /// <param name="id">The identifier (the root unit's).</param>
    /// <param name="code">The code (the root unit's).</param>
    /// <param name="name">The name (the root unit's).</param>
    /// <param name="databaseName">The name of the organization's database.</param>
    /// <param name="shortName">The abbreviation (the root unit's).</param>
    public Organization(Guid id, string code, string name, string databaseName, string? shortName = null)
    {
        Id = id;
        Code = Guard.Code(code, OrganizationUnit.CodeMaxLength);
        Name = Guard.Text(name, OrganizationUnit.NameMaxLength, "Назва");
        ShortName = Guard.OptionalText(shortName, OrganizationUnit.ShortNameMaxLength, "Скорочена назва");
        DatabaseName = Guard.Text(databaseName, DatabaseNameMaxLength, "База даних");
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Organization"/> class for EF Core materialization.
    /// </summary>
    private Organization()
    {
        Code = string.Empty;
        Name = string.Empty;
        DatabaseName = string.Empty;
    }

    /// <summary>
    /// Gets the identifier (equal to the root unit in the organization's database).
    /// </summary>
    public Guid Id { get; private init; }

    /// <summary>
    /// Gets the code (shown in addresses: <c>/o/{code}</c>).
    /// </summary>
    public string Code { get; private set; }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the abbreviation (shown where the organization must stay short: the switcher, list labels).
    /// </summary>
    public string? ShortName { get; private set; }

    /// <summary>
    /// Gets the name of the organization's database (fixed at creation: renaming the organization keeps it).
    /// </summary>
    public string DatabaseName { get; private set; }

    /// <summary>
    /// Gets the state.
    /// </summary>
    public OrganizationState State { get; private set; } = OrganizationState.Active;

    /// <summary>
    /// Gets a value indicating whether the organization works (only an active one answers requests).
    /// </summary>
    public bool IsActive => State == OrganizationState.Active;

    /// <summary>
    /// Gets the last migration applied to the organization's database (null before the first one).
    /// </summary>
    public string? SchemaVersion { get; private set; }

    /// <summary>
    /// Gets when the database was last brought to <see cref="SchemaVersion"/>.
    /// </summary>
    public DateTimeOffset? MigratedAt { get; private set; }

    /// <summary>
    /// Gets the password of the role that owns the database and runs the migrations, encrypted (null when the
    /// organization uses the master's credentials).
    /// </summary>
    [AuditMask]
    public string? OwnerPassword { get; private set; }

    /// <summary>
    /// Gets the password of the role the application works with (data only, no DDL), encrypted (null when the
    /// organization uses the master's credentials).
    /// </summary>
    [AuditMask]
    public string? AppPassword { get; private set; }

    /// <summary>
    /// Gets the new password of the owner role while a rotation is under way, encrypted: stored before the roles get it,
    /// so an interrupted rotation is settled at the next start by trying which passwords sign in.
    /// </summary>
    [AuditMask]
    public string? PendingOwnerPassword { get; private set; }

    /// <summary>
    /// Gets the new password of the application role while a rotation is under way, encrypted.
    /// </summary>
    [AuditMask]
    public string? PendingAppPassword { get; private set; }

    /// <summary>
    /// Gets the key of the organization's files (AES-256), encrypted: the one new files are written with.
    /// </summary>
    [AuditMask]
    public string? FileKey { get; private set; }

    /// <summary>
    /// Gets the previous key of the organization's files while they are written again with <see cref="FileKey"/> (audit
    /// finding DB-12), encrypted; null when no change of the key is under way.
    /// </summary>
    [AuditMask]
    public string? PreviousFileKey { get; private set; }

    /// <summary>
    /// Gets when the key of the files was last changed (null: it is the one the organization was registered with).
    /// </summary>
    public DateTimeOffset? FileKeyChangedAt { get; private set; }

    /// <summary>
    /// Gets the unit type the administrator chose for the root unit (kept from the registration, so a creation finished
    /// in the background or by a start uses it, review I8.1; null for organizations registered before it was kept).
    /// </summary>
    public Guid? RootTypeId { get; private set; }

    /// <summary>
    /// Gets the display order the administrator chose for the root unit.
    /// </summary>
    public int RootSortOrder { get; private set; }

    /// <summary>
    /// Gets how far the creation has come (null once the organization exists).
    /// </summary>
    public OrganizationCreationStep? CreationStep { get; private set; }

    /// <summary>
    /// Gets who asked for the organization (the platform administrator; null when the server created it).
    /// </summary>
    public Guid? RequestedBy { get; private set; }

    /// <summary>
    /// Gets why the last attempt of the deletion failed (the failure's type and message without the secrets of a
    /// connection string; review R5-V05), or <see langword="null"/> while none did. The deletion goes on being tried, so it
    /// explains to the platform administrator why the organization is still being deleted.
    /// </summary>
    public string? DeletionError { get; private set; }

    /// <summary>
    /// Gets when that attempt failed.
    /// </summary>
    public DateTimeOffset? DeletionFailedAt { get; private set; }

    /// <summary>
    /// Gets the sealed decision of a platform administrator to delete the organization (audit DB-01): Data Protection's
    /// token over the organization, the name of its database and the moment it is due. The background work and the start
    /// drop nothing without a valid one, so a changed <see cref="State"/> alone deletes no database.
    /// </summary>
    [AuditMask]
    public string? DeletionTicket { get; private set; }

    /// <summary>
    /// Gets the moment the decided deletion is carried out (null: no deletion is decided): until then the database and
    /// the files stay whole and the deletion can be cancelled.
    /// </summary>
    public DateTimeOffset? DeleteAfter { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; set; }

    /// <inheritdoc />
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>
    /// Follows the code and names of the root unit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="shortName">The abbreviation.</param>
    public void Rename(string code, string name, string? shortName)
    {
        // Every value is checked before any is changed: a refused rename leaves the organization as it was.
        var newCode = Guard.Code(code, OrganizationUnit.CodeMaxLength);
        var newName = Guard.Text(name, OrganizationUnit.NameMaxLength, "Назва");
        var newShortName = Guard.OptionalText(shortName, OrganizationUnit.ShortNameMaxLength, "Скорочена назва");
        (Code, Name, ShortName) = (newCode, newName, newShortName);
    }

    /// <summary>
    /// Starts the creation: the row is saved before the roles and the database exist.
    /// </summary>
    /// <param name="ownerPassword">The encrypted password of the owner role (null: the master's credentials).</param>
    /// <param name="appPassword">The encrypted password of the application role (null: the master's credentials).</param>
    /// <param name="fileKey">The encrypted key of the files.</param>
    /// <param name="rootTypeId">The unit type of the root unit (null: the first organization type when it is written).</param>
    /// <param name="rootSortOrder">The display order of the root unit.</param>
    /// <param name="requestedBy">Who asked for the organization.</param>
    public void BeginCreation(string? ownerPassword, string? appPassword, string fileKey, Guid? rootTypeId = null, int rootSortOrder = 0, Guid? requestedBy = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileKey);
        State = OrganizationState.Creating;
        CreationStep = OrganizationCreationStep.Queued;
        OwnerPassword = ownerPassword;
        AppPassword = appPassword;
        FileKey = fileKey;
        RootTypeId = rootTypeId;
        RootSortOrder = rootSortOrder;
        RequestedBy = requestedBy;
    }

    /// <summary>
    /// Records the step the creation has reached.
    /// </summary>
    /// <param name="step">The step.</param>
    public void Advance(OrganizationCreationStep step)
    {
        if (State != OrganizationState.Creating)
        {
            throw new InvalidOperationException("Only an organization being created advances its creation.");
        }

        CreationStep = step;
    }

    /// <summary>
    /// Records the new passwords of a rotation before the roles get them (the first phase).
    /// </summary>
    /// <param name="ownerPassword">The encrypted new password of the owner role.</param>
    /// <param name="appPassword">The encrypted new password of the application role.</param>
    public void BeginPasswordChange(string ownerPassword, string appPassword)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerPassword);
        ArgumentException.ThrowIfNullOrEmpty(appPassword);
        if (PendingOwnerPassword is not null)
        {
            throw new DomainException(Texts.T("Паролі цієї організації вже змінюють."));
        }

        if (State is not (OrganizationState.Active or OrganizationState.Suspended))
        {
            throw new DomainException(Texts.T("Змінити паролі можна лише в активної або призупиненої організації."));
        }

        PendingOwnerPassword = ownerPassword;
        PendingAppPassword = appPassword;
    }

    /// <summary>
    /// Makes the new passwords the current ones once the roles have them (the second phase).
    /// </summary>
    public void CompletePasswordChange()
    {
        if (PendingOwnerPassword is null || PendingAppPassword is null)
        {
            throw new InvalidOperationException("No password change is under way.");
        }

        OwnerPassword = PendingOwnerPassword;
        AppPassword = PendingAppPassword;
        PendingOwnerPassword = PendingAppPassword = null;
    }

    /// <summary>
    /// Forgets the new passwords of a rotation the roles never got (the current ones stay).
    /// </summary>
    public void AbandonPasswordChange() => PendingOwnerPassword = PendingAppPassword = null;

    /// <summary>
    /// Gives the organization's files a new key (audit finding DB-12): new files are written with it at once, and the
    /// previous one is kept until every file is written again (<see cref="CompleteFileKeyChange"/>).
    /// </summary>
    /// <param name="fileKey">The encrypted new key.</param>
    /// <param name="now">The moment.</param>
    public void BeginFileKeyChange(string fileKey, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileKey);
        if (PreviousFileKey is not null)
        {
            throw new InvalidOperationException("A change of the file key is under way: its previous key still opens files.");
        }

        if (State is not (OrganizationState.Active or OrganizationState.Suspended))
        {
            throw new InvalidOperationException("Only an active or suspended organization gets a new file key.");
        }

        PreviousFileKey = FileKey ?? throw new InvalidOperationException("The organization has no file key to change.");
        FileKey = fileKey;
        FileKeyChangedAt = now;
    }

    /// <summary>
    /// Forgets the previous key once every file reads with the current one.
    /// </summary>
    public void CompleteFileKeyChange() => PreviousFileKey = null;

    /// <summary>
    /// Records that the database was brought to a migration.
    /// </summary>
    /// <param name="schemaVersion">The last applied migration.</param>
    /// <param name="at">When.</param>
    public void Migrated(string schemaVersion, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrEmpty(schemaVersion);
        SchemaVersion = schemaVersion.Length <= SchemaVersionMaxLength ? schemaVersion : throw new ArgumentException("The schema version is too long.", nameof(schemaVersion));
        MigratedAt = at;
    }

    /// <summary>
    /// Opens the organization for requests (after its creation or a suspension).
    /// </summary>
    public void Activate()
    {
        if (State == OrganizationState.Deleting)
        {
            throw new DomainException(Texts.T("Організацію вже видаляють."));
        }

        State = OrganizationState.Active;
        CreationStep = null;
    }

    /// <summary>
    /// Checks that a backup may be restored into the organization: only a suspended one (nobody works in it).
    /// </summary>
    public void EnsureRestorable()
    {
        if (State != OrganizationState.Suspended)
        {
            throw new DomainException(Texts.T("Відновити резервну копію можна лише для призупиненої організації."));
        }
    }

    /// <summary>
    /// Suspends the organization: no requests, the data stays.
    /// </summary>
    public void Suspend()
    {
        if (State != OrganizationState.Active)
        {
            throw new DomainException(Texts.T("Призупинити можна лише активну організацію."));
        }

        State = OrganizationState.Suspended;
    }

    /// <summary>
    /// Starts the deletion: only of a suspended organization (an active one is suspended first; one that is being
    /// deleted already is not deleted twice; one that is being created is not deleted under the creation's feet: a failed
    /// creation removes itself, and an interrupted one is finished by the next start, review M17).
    /// </summary>
    /// <param name="ticket">The sealed decision (<see cref="DeletionTicket"/>).</param>
    /// <param name="due">When it is carried out.</param>
    public void BeginDeletion(string ticket, DateTimeOffset due)
    {
        if (State != OrganizationState.Suspended)
        {
            throw new DomainException(Texts.T("Спершу призупиніть організацію."));
        }

        State = OrganizationState.Deleting;
        DecideDeletion(ticket, due);
    }

    /// <summary>
    /// Replaces the decision of an organization being deleted already: at once instead of later, or confirmed again when
    /// the stored decision is missing or not valid.
    /// </summary>
    /// <param name="ticket">The sealed decision.</param>
    /// <param name="due">When it is carried out.</param>
    public void DecideDeletion(string ticket, DateTimeOffset due)
    {
        ArgumentException.ThrowIfNullOrEmpty(ticket);
        if (State != OrganizationState.Deleting)
        {
            throw new InvalidOperationException("Only an organization being deleted gets another decision of its deletion.");
        }

        DeletionTicket = ticket;
        DeleteAfter = due;
        DeletionError = null;
        DeletionFailedAt = null;
    }

    /// <summary>
    /// Takes the deletion back while nothing is deleted yet: the organization is suspended again.
    /// </summary>
    public void CancelDeletion()
    {
        if (State != OrganizationState.Deleting)
        {
            throw new DomainException(Texts.T("Цю організацію не видаляють: скасовувати нічого."));
        }

        State = OrganizationState.Suspended;
        DeletionTicket = null;
        DeleteAfter = null;
        DeletionError = null;
        DeletionFailedAt = null;
    }
}
