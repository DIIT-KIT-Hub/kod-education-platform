using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Contracts.Options;

/// <summary>
/// When the keepers of a contract are reminded of its end (section <c>Documents:Contracts</c>).
/// </summary>
public sealed class ContractOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Contracts";

    /// <summary>
    /// The longest reminder ahead.
    /// </summary>
    public const int MaxRemindDays = 365;

    /// <summary>
    /// The reminders of a cabinet that sets none.
    /// </summary>
    private static readonly int[] DefaultRemindDays = [60, 30, 7];

    /// <summary>
    /// Gets how many days before the end the keepers are reminded, each once (none: 60, 30 and 7).
    /// </summary>
    public IList<int> RemindDays { get; } = [];

    /// <summary>
    /// Gets the reminders in force, the closest to the end first.
    /// </summary>
    public IReadOnlyList<int> Reminders => [.. (RemindDays.Count > 0 ? RemindDays : DefaultRemindDays).Distinct().Order()];

    /// <summary>
    /// Gets how many days ahead the end of a contract counts as close: the earliest reminder.
    /// </summary>
    public int SoonDays => Reminders[^1];

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RemindDays.Count > 10 || RemindDays.Any(static d => d is < 1 or > MaxRemindDays))
        {
            yield return new ValidationResult($"{SectionName}:{nameof(RemindDays)} takes at most 10 numbers from 1 to {MaxRemindDays}.", [nameof(RemindDays)]);
        }
    }
}
