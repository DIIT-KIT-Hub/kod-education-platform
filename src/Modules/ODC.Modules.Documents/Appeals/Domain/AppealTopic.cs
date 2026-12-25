using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// A topic of appeals, chosen from the organization's own list.
/// </summary>
public sealed class AppealTopic : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 150;

    /// <summary>
    /// The highest <see cref="SortOrder"/>.
    /// </summary>
    public const int MaxSortOrder = 10_000;

    /// <summary>
    /// How many topics a database may have.
    /// </summary>
    public const int MaxTopics = 200;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppealTopic"/> class.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="sortOrder">The place in lists.</param>
    public AppealTopic(string name, int sortOrder)
    {
        Name = string.Empty;
        Change(name, sortOrder, isActive: true);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AppealTopic"/> class for EF Core materialization.
    /// </summary>
    private AppealTopic()
    {
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the name (unique whatever its case).
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the place in lists.
    /// </summary>
    public int SortOrder { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the topic is offered to registrars.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Changes the topic.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="sortOrder">The place in lists.</param>
    /// <param name="isActive">Whether it is offered.</param>
    public void Change(string name, int sortOrder, bool isActive)
    {
        if (sortOrder is < 0 or > MaxSortOrder)
        {
            throw new DomainException(Texts.T("Порядок має бути числом від 0 до {0}.", MaxSortOrder));
        }

        Name = Guard.Text(name, NameMaxLength, "Назва");
        SortOrder = sortOrder;
        IsActive = isActive;
    }
}
