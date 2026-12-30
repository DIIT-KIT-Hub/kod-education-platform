using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Dtos;

/// <summary>
/// A registration journal.
/// </summary>
/// <param name="Id">The journal.</param>
/// <param name="Code">The stable code.</param>
/// <param name="Name">The name (of a built-in one translated: it cannot be changed).</param>
/// <param name="Flow">The flow of the documents it takes.</param>
/// <param name="IndexTemplate">The template of the indexes.</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether documents are registered in it.</param>
/// <param name="IsBuiltIn">Whether the cabinet brought it.</param>
/// <param name="UnitIds">The units whose documents it takes, with those under them; none for every unit.</param>
/// <param name="CanRead">Whether the user reads its book.</param>
/// <param name="CanDelete">Whether it may be deleted.</param>
/// <param name="EntryCount">How many documents it holds.</param>
/// <param name="Revision">The revision a change of the journal names, for whoever keeps the journals.</param>
public sealed record RegistrationJournalDto(
    Guid Id,
    string Code,
    string Name,
    DocumentFlow Flow,
    string IndexTemplate,
    int SortOrder,
    bool IsActive,
    bool IsBuiltIn,
    IReadOnlyList<Guid> UnitIds,
    bool CanRead,
    bool CanDelete,
    int EntryCount,
    string? Revision);
