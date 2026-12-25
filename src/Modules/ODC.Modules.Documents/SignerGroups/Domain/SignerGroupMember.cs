using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.SignerGroups.Domain;

/// <summary>
/// A person of a <see cref="SignerGroup"/>.
/// </summary>
public sealed class SignerGroupMember : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignerGroupMember"/> class.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <param name="userId">The person.</param>
    internal SignerGroupMember(Guid groupId, Guid userId)
    {
        GroupId = groupId;
        UserId = userId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignerGroupMember"/> class for EF Core materialization.
    /// </summary>
    private SignerGroupMember()
    {
    }

    /// <summary>
    /// Gets the group.
    /// </summary>
    public Guid GroupId { get; private set; }

    /// <summary>
    /// Gets the person.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the person.
    /// </summary>
    public Member? User { get; private set; }
}
