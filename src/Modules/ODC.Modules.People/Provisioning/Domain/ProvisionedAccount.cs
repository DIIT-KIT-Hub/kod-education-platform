using ODC.SharedKernel.Domain;

namespace ODC.Modules.People.Provisioning.Domain;

/// <summary>
/// The mark of an account a provisioning connection of an organization created: which one, who the person is in the
/// organization's own system and which position the connection gave. It outlives the connection, so the card of the account
/// still says where it came from.
/// </summary>
public sealed class ProvisionedAccount : Entity
{
    /// <summary>The longest name of a connection.</summary>
    public const int ConnectionNameMaxLength = 64;

    /// <summary>The longest identifier of a person in the organization's system.</summary>
    public const int ExternalIdMaxLength = 256;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProvisionedAccount"/> class.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="now">The current moment.</param>
    public ProvisionedAccount(Guid userId, Guid organizationId, DateTimeOffset now)
    {
        UserId = userId;
        OrganizationId = organizationId;
        CreatedAt = now;
        UpdatedAt = now;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ProvisionedAccount"/> class for EF Core.
    /// </summary>
    private ProvisionedAccount()
    {
    }

    /// <summary>Gets the account.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Gets the organization whose connection created it.</summary>
    public Guid OrganizationId { get; private set; }

    /// <summary>Gets the connection that keeps the account now, or kept it last.</summary>
    public Guid ConnectionId { get; private set; }

    /// <summary>Gets the name of that connection.</summary>
    public string ConnectionName { get; private set; } = string.Empty;

    /// <summary>Gets the unit of the position the connection gave.</summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>Gets the role of that position.</summary>
    public Guid RoleId { get; private set; }

    /// <summary>Gets the identifier of the person in the organization's system.</summary>
    public string? ExternalId { get; private set; }

    /// <summary>Gets the moment the connection created the account.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets the moment of the last change of the mark.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Gets the moment the connection let the account go, or <see langword="null"/> while it keeps it.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    /// <summary>
    /// Puts the account under a connection.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="connectionName">Its name.</param>
    /// <param name="unitId">The unit of the position it gives.</param>
    /// <param name="roleId">The role of that position.</param>
    /// <param name="now">The current moment.</param>
    public void Keep(Guid connectionId, string connectionName, Guid unitId, Guid roleId, DateTimeOffset now)
    {
        ConnectionId = connectionId;
        ConnectionName = Guard.Text(connectionName, ConnectionNameMaxLength, "Назва з'єднання");
        OrganizationUnitId = unitId;
        RoleId = roleId;
        RemovedAt = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// Sets who the person is in the organization's system.
    /// </summary>
    /// <param name="externalId">The identifier.</param>
    /// <param name="now">The current moment.</param>
    public void Identify(string? externalId, DateTimeOffset now)
    {
        ExternalId = Guard.OptionalText(externalId, ExternalIdMaxLength, "Зовнішній ідентифікатор");
        UpdatedAt = now;
    }

    /// <summary>
    /// Lets the account go; the identifier is free for another account then.
    /// </summary>
    /// <param name="now">The current moment.</param>
    public void Remove(DateTimeOffset now)
    {
        ExternalId = null;
        RemovedAt = now;
        UpdatedAt = now;
    }
}
