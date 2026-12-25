using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// A day the organization does not work besides the weekends. The keeper of the appeals enters them: the cabinet brings none.
/// </summary>
public sealed class NonWorkingDay : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 150;

    /// <summary>
    /// Initializes a new instance of the <see cref="NonWorkingDay"/> class.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="name">Why nobody works.</param>
    public NonWorkingDay(DateOnly day, string name)
    {
        Day = day;
        Name = Guard.Text(name, NameMaxLength, "Назва");
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NonWorkingDay"/> class for EF Core materialization.
    /// </summary>
    private NonWorkingDay()
    {
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the day (unique).
    /// </summary>
    public DateOnly Day { get; private set; }

    /// <summary>
    /// Gets why nobody works.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Changes the day and its name.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="name">Why nobody works.</param>
    public void Change(DateOnly day, string name)
    {
        Name = Guard.Text(name, NameMaxLength, "Назва");
        Day = day;
    }
}
