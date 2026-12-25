using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Integrations.Scim.Connections.Domain;

/// <summary>
/// A provisioning connection: the identity system of one organization creates, changes and blocks accounts there by SCIM 2.0.
/// Everybody it creates gets one position, the role in the unit named here. Only the SHA-256 of its token is kept (256 random
/// bits need no slow hash). A revoked connection keeps its row: a new one of the organization takes its people over by it.
/// </summary>
public sealed class ScimConnection : Entity
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 64;

    /// <summary>The length of a SHA-256.</summary>
    public const int HashLength = 32;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScimConnection"/> class.
    /// </summary>
    /// <param name="id">The identifier (a part of the token).</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="name">The name.</param>
    /// <param name="unitId">The unit new people work in.</param>
    /// <param name="roleId">Their role.</param>
    /// <param name="createdById">Who created it.</param>
    /// <param name="createdAt">The current moment.</param>
    public ScimConnection(Guid id, Guid organizationId, string name, Guid unitId, Guid roleId, Guid createdById, DateTimeOffset createdAt)
    {
        Id = id;
        OrganizationId = organizationId;
        Name = Guard.Text(name, NameMaxLength, "Назва з'єднання");
        OrganizationUnitId = unitId;
        RoleId = roleId;
        CreatedById = createdById;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScimConnection"/> class for EF Core.
    /// </summary>
    private ScimConnection()
    {
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; private set; }

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the unit new people work in.</summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>Gets the role of new people there.</summary>
    public Guid RoleId { get; private set; }

    /// <summary>Gets who created it, while their account exists.</summary>
    public Guid? CreatedById { get; private set; }

    /// <summary>Gets the SHA-256 of the secret of the token in force.</summary>
    [AuditMask]
    public byte[] TokenHash { get; private set; } = [];

    /// <summary>Gets the moment it was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets the moment the token stops working.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Gets the moment of the last use, to a few minutes.</summary>
    [AuditIgnore]
    public DateTimeOffset? LastUsedAt { get; private set; }

    /// <summary>Gets the moment it was revoked.</summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// Gives the connection a token; the former one stops working.
    /// </summary>
    /// <param name="tokenHash">The SHA-256 of its secret.</param>
    /// <param name="expiresAt">When it stops working.</param>
    public void Issue(byte[] tokenHash, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Revokes the connection for good.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <returns><see langword="false"/> when it was revoked before.</returns>
    public bool End(DateTimeOffset now)
    {
        if (EndedAt is not null)
        {
            return false;
        }

        EndedAt = now;
        return true;
    }
}
