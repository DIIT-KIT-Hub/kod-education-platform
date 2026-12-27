using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Letterheads.Domain;

namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// What an administrator sets of a document type besides its code and name.
/// </summary>
/// <param name="Description">What the type is for.</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether authors may choose it.</param>
/// <param name="NumberTemplate">The template of the registration numbers (none: the default one).</param>
/// <param name="HasOwnNumbers">Whether it counts on its own.</param>
/// <param name="DefaultRouteId">The base route offered for a new document.</param>
/// <param name="Fields">The own fields in their order.</param>
/// <param name="NumberedAt">When its documents get their numbers.</param>
/// <param name="JournalId">The journal its documents are registered in, if any.</param>
/// <param name="IsContract">Whether its documents are contracts.</param>
/// <param name="LetterheadId">The letterhead of its documents written in the cabinet, if any.</param>
/// <param name="LetterheadRequisites">What is printed on the letterhead besides it.</param>
/// <param name="RequiresSignedResolutions">Whether the resolutions on its documents must be signed.</param>
/// <param name="Signs">The signs by which a file is taken for the type (none: those the cabinet brings).</param>
public sealed record DocumentTypeSettings(
    string? Description,
    int SortOrder,
    bool IsActive,
    string? NumberTemplate,
    bool HasOwnNumbers,
    Guid? DefaultRouteId,
    IReadOnlyList<DocumentFieldDefinition> Fields,
    DocumentNumbering NumberedAt = DocumentNumbering.OnCreation,
    Guid? JournalId = null,
    bool IsContract = false,
    Guid? LetterheadId = null,
    LetterheadRequisites? LetterheadRequisites = null,
    bool RequiresSignedResolutions = false,
    IReadOnlyList<TypeSign>? Signs = null)
{
    /// <summary>
    /// Sets them on a type.
    /// </summary>
    /// <param name="type">The type.</param>
    public void ApplyTo(DocumentType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        type.Describe(Description, SortOrder, IsActive);
        type.Number(NumberTemplate, HasOwnNumbers);
        type.OfferRoute(DefaultRouteId);
        type.Define(Fields);
        type.RegisterIn(NumberedAt, JournalId);
        type.TreatAsContract(IsContract);
        type.PrintOn(LetterheadId, LetterheadRequisites);
        type.RequireSignedResolutions(RequiresSignedResolutions);
        type.RecognizeBy(Signs);
    }
}
