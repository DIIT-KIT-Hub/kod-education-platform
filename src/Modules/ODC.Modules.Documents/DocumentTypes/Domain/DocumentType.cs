using ODC.Modules.Documents.Letterheads.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// A type of documents of the organization's database (nested organizations share it): its name, the fields its documents
/// have, how they are numbered and the route offered for a new one. The built-in ones (<see cref="BuiltInDocumentTypes"/>) keep
/// their code and name; everything else of them is the organization's to set.
/// </summary>
public sealed class DocumentType : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Code"/>.
    /// </summary>
    public const int CodeMaxLength = 32;

    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 100;

    /// <summary>
    /// Maximum length of <see cref="Description"/>.
    /// </summary>
    public const int DescriptionMaxLength = 500;

    /// <summary>
    /// The highest <see cref="SortOrder"/>.
    /// </summary>
    public const int MaxSortOrder = 10_000;

    /// <summary>
    /// How many types a database may have, the built-in ones too.
    /// </summary>
    public const int MaxTypes = 100;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentType"/> class: a type of the organization's own.
    /// </summary>
    /// <param name="code">The stable code.</param>
    /// <param name="name">The name.</param>
    public DocumentType(string code, string name)
    {
        Code = Guard.Code(code, CodeMaxLength);
        Name = Guard.Text(name, NameMaxLength, "Назва");
        IsActive = true;
        NumberTemplate = NumberTemplates.Default;
        Fields = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentType"/> class: a built-in type the migration writes.
    /// </summary>
    /// <param name="id">The key, fixed by the release that brings the type.</param>
    /// <param name="code">The code.</param>
    /// <param name="name">The Ukrainian name (translated when shown).</param>
    /// <param name="sortOrder">The place in lists.</param>
    /// <param name="isContract">Whether its documents are contracts.</param>
    internal DocumentType(Guid id, string code, string name, int sortOrder, bool isContract = false)
    {
        Id = id;
        Code = code;
        Name = name;
        SortOrder = sortOrder;
        IsActive = true;
        IsBuiltIn = true;
        IsContract = isContract;
        NumberTemplate = NumberTemplates.Default;
        Fields = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentType"/> class for EF Core materialization.
    /// </summary>
    private DocumentType()
    {
        Code = string.Empty;
        Name = string.Empty;
        NumberTemplate = string.Empty;
        Fields = [];
    }

    /// <summary>
    /// Gets the stable code (unique whatever its case); numbers may carry it.
    /// </summary>
    public string Code { get; private set; }

    /// <summary>
    /// Gets the name (unique whatever its case). The one of a built-in type is Ukrainian and is translated when shown.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets what the type is for.
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    /// Gets the place in lists.
    /// </summary>
    public int SortOrder { get; private set; }

    /// <summary>
    /// Gets a value indicating whether authors may choose the type. A document that has an inactive one keeps it.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the cabinet brought the type: its code and name stay, and it is never deleted.
    /// </summary>
    public bool IsBuiltIn { get; private set; }

    /// <summary>
    /// Gets the template of the registration numbers (<see cref="NumberTemplates"/>).
    /// </summary>
    public string NumberTemplate { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the type counts its documents on its own, from one every year, instead of sharing the
    /// organization's counter.
    /// </summary>
    public bool HasOwnNumbers { get; private set; }

    /// <summary>
    /// Gets the base route of the organization offered for a new document of the type, if any.
    /// </summary>
    public Guid? DefaultRouteId { get; private set; }

    /// <summary>
    /// Gets the fields the type adds to its documents, in their order.
    /// </summary>
    public IReadOnlyList<DocumentFieldDefinition> Fields { get; private set; }

    /// <summary>
    /// Gets when the documents of the type get their numbers.
    /// </summary>
    public DocumentNumbering NumberedAt { get; private set; }

    /// <summary>
    /// Gets the journal the documents of the type are registered in as their routes end, if any.
    /// </summary>
    public Guid? JournalId { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the documents of the type are contracts: they have a card of terms and stand in the
    /// register of contracts.
    /// </summary>
    public bool IsContract { get; private set; }

    /// <summary>
    /// Gets the letterhead of the documents written in the cabinet, if any. A file made from a template or uploaded has none.
    /// </summary>
    public Guid? LetterheadId { get; private set; }

    /// <summary>
    /// Gets what is printed on the letterhead besides it; none without one.
    /// </summary>
    public LetterheadRequisites? LetterheadRequisites { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a resolution on a document of the type is given to its people only once its author
    /// signed it.
    /// </summary>
    public bool RequiresSignedResolutions { get; private set; }

    /// <summary>
    /// Gets the signs by which a file is taken for a document of the type; <see langword="null"/> for those the cabinet
    /// brings (<see cref="BuiltInTypeSigns"/>).
    /// </summary>
    public IReadOnlyList<TypeSign>? Signs { get; private set; }

    /// <summary>
    /// Changes the name of an own type; a built-in one keeps its name.
    /// </summary>
    /// <param name="name">The name.</param>
    public void Rename(string name)
    {
        if (!IsBuiltIn)
        {
            Name = Guard.Text(name, NameMaxLength, "Назва");
        }
    }

    /// <summary>
    /// Sets what the lists show and whether authors may choose the type.
    /// </summary>
    /// <param name="description">What the type is for.</param>
    /// <param name="sortOrder">The place in lists.</param>
    /// <param name="isActive">Whether authors may choose it.</param>
    public void Describe(string? description, int sortOrder, bool isActive)
    {
        if (sortOrder is < 0 or > MaxSortOrder)
        {
            throw new DomainException(Texts.T("Порядок має бути числом від 0 до {0}.", MaxSortOrder));
        }

        Description = Guard.OptionalText(description, DescriptionMaxLength, "Опис");
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    /// <summary>
    /// Sets how the documents of the type are numbered; the documents registered before keep their numbers.
    /// </summary>
    /// <param name="template">The template (blank: the default one).</param>
    /// <param name="hasOwnNumbers">Whether the type counts on its own.</param>
    public void Number(string? template, bool hasOwnNumbers)
    {
        NumberTemplate = NumberTemplates.Check(template, hasOwnNumbers);
        HasOwnNumbers = hasOwnNumbers;
    }

    /// <summary>
    /// Sets when the documents of the type get their numbers and which journal registers them.
    /// </summary>
    /// <param name="numberedAt">When.</param>
    /// <param name="journalId">The journal, or none.</param>
    public void RegisterIn(DocumentNumbering numberedAt, Guid? journalId)
    {
        NumberedAt = numberedAt;
        JournalId = journalId;
    }

    /// <summary>
    /// Sets the route offered for a new document of the type.
    /// </summary>
    /// <param name="routeId">A base route of the organization, or none.</param>
    public void OfferRoute(Guid? routeId) => DefaultRouteId = routeId;

    /// <summary>
    /// Sets whether the documents of an own type are contracts; a built-in one stays what the cabinet made it. The cards
    /// filled in before are kept, and shown again once the type is a contract again.
    /// </summary>
    /// <param name="isContract">Whether they are.</param>
    public void TreatAsContract(bool isContract)
    {
        if (!IsBuiltIn)
        {
            IsContract = isContract;
        }
    }

    /// <summary>
    /// Sets the letterhead of the documents written in the cabinet. The files made before stay as they are until their
    /// authors make them anew.
    /// </summary>
    /// <param name="letterheadId">The letterhead, or none.</param>
    /// <param name="requisites">What is printed on it besides.</param>
    public void PrintOn(Guid? letterheadId, LetterheadRequisites? requisites)
    {
        LetterheadId = requisites is null ? null : letterheadId;
        LetterheadRequisites = letterheadId is null ? null : requisites?.Checked();
    }

    /// <summary>
    /// Sets whether the resolutions on the documents of the type, a built-in one too, must be signed; those written before
    /// stay as they are.
    /// </summary>
    /// <param name="isRequired">Whether they must.</param>
    public void RequireSignedResolutions(bool isRequired) => RequiresSignedResolutions = isRequired;

    /// <summary>
    /// Replaces the fields; the documents saved before keep their values until they are saved again.
    /// </summary>
    /// <param name="fields">The definitions in their order.</param>
    public void Define(IReadOnlyList<DocumentFieldDefinition> fields)
    {
        var defined = DocumentFields.Define(fields);
        if (!defined.SequenceEqual(Fields))
        {
            Fields = defined;
        }
    }

    /// <summary>
    /// Sets the signs by which a file is taken for a document of the type.
    /// </summary>
    /// <param name="signs">The signs, or <see langword="null"/> for those the cabinet brings.</param>
    public void RecognizeBy(IReadOnlyList<TypeSign>? signs)
    {
        var defined = signs is null ? null : TypeSign.Define(signs);
        if (defined is null || Signs is null || !defined.SequenceEqual(Signs))
        {
            Signs = defined;
        }
    }

    /// <summary>
    /// Refuses the deletion of a built-in type.
    /// </summary>
    public void EnsureDeletable()
    {
        if (IsBuiltIn)
        {
            throw new DomainException(Texts.T("Вбудований вид документа не можна видалити. Зробіть його неактивним, щоб автори його не обирали."));
        }
    }
}
