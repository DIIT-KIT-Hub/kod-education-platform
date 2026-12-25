using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Dtos;

/// <summary>
/// What may be changed of a journal besides its name; the units limit it to their documents.
/// </summary>
/// <param name="IndexTemplate">The template of the next indexes (blank: the default one).</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether documents are registered in it.</param>
/// <param name="UnitIds">The units whose documents it takes, with those under them; none for every unit.</param>
public sealed record RegistrationJournalSettingsDto(string? IndexTemplate, int SortOrder, bool IsActive, IReadOnlyList<Guid> UnitIds)
{
    /// <summary>
    /// Gives a journal the settings.
    /// </summary>
    /// <param name="journal">The journal.</param>
    internal void ApplyTo(RegistrationJournal journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        journal.Number(IndexTemplate);
        journal.Place(SortOrder, IsActive);
        journal.LimitTo(UnitIds);
    }
}
