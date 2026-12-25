using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.SignerGroups.Domain;

/// <summary>
/// A named list of colleagues a step of a route may be addressed to («Бухгалтерія»): whoever of them acts first does it
/// for all (aggregate root).
/// </summary>
public sealed class SignerGroup : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 100;

    /// <summary>
    /// How many people a group holds.
    /// </summary>
    public const int MaxMembers = Document.MaxSigners;

    /// <summary>
    /// How many groups an organization may keep.
    /// </summary>
    public const int MaxGroups = 100;

    /// <summary>
    /// The people of the group.
    /// </summary>
    private readonly List<SignerGroupMember> _members = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SignerGroup"/> class.
    /// </summary>
    /// <param name="name">The name, unique in the organization.</param>
    public SignerGroup(string name) => Name = Guard.Text(name, NameMaxLength, "Назва");

    /// <summary>
    /// Initializes a new instance of the <see cref="SignerGroup"/> class for EF Core materialization.
    /// </summary>
    private SignerGroup() => Name = string.Empty;

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the people of the group.
    /// </summary>
    public IReadOnlyCollection<SignerGroupMember> Members => _members;

    /// <summary>
    /// Renames the group. The routes already written keep the name they were written with.
    /// </summary>
    /// <param name="name">The name.</param>
    public void Rename(string name) => Name = Guard.Text(name, NameMaxLength, "Назва");

    /// <summary>
    /// Sets the people of the group.
    /// </summary>
    /// <param name="userIds">The people.</param>
    public void SetMembers(IReadOnlyCollection<Guid> userIds)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var people = userIds.ToHashSet();
        if (people.Count == 0)
        {
            throw new DomainException(Texts.T("Додайте до групи хоча б одну людину."));
        }

        if (people.Count > MaxMembers)
        {
            throw new DomainException(Texts.T("У групі може бути щонайбільше {0} людей.", MaxMembers));
        }

        _members.RemoveAll(m => !people.Contains(m.UserId));
        _members.AddRange(people.Where(id => !_members.Exists(m => m.UserId == id)).Select(id => new SignerGroupMember(Id, id)).ToList());
    }
}
