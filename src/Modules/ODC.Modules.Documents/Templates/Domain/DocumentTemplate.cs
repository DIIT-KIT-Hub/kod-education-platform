using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Templates.Domain;

/// <summary>
/// A Word file (.docx) with places for the data of a document of one type: a new document's file is made from it. The file
/// itself is prepared in an office program; the cabinet only fills its places in.
/// </summary>
public sealed class DocumentTemplate : AuditableEntity
{
    /// <summary>
    /// Maximum length of the name.
    /// </summary>
    public const int NameMaxLength = 150;

    /// <summary>
    /// How many templates one type of documents may have.
    /// </summary>
    public const int MaxPerType = 20;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentTemplate"/> class.
    /// </summary>
    /// <param name="documentTypeId">The type of documents made from it.</param>
    /// <param name="name">The name.</param>
    /// <param name="file">The stored file.</param>
    /// <param name="placeholders">The places the file holds.</param>
    /// <param name="userId">Who uploaded it.</param>
    /// <param name="moment">The current moment.</param>
    public DocumentTemplate(Guid documentTypeId, string? name, StoredFile file, IReadOnlyList<string> placeholders, Guid userId, DateTimeOffset moment)
    {
        DocumentTypeId = documentTypeId;
        Name = Guard.Text(name, NameMaxLength, "Назва шаблону");
        File = file ?? throw new ArgumentNullException(nameof(file));
        Placeholders = placeholders ?? throw new ArgumentNullException(nameof(placeholders));
        UploadedById = userId;
        UploadedAt = moment;
        IsActive = true;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentTemplate"/> class for EF Core materialization.
    /// </summary>
    private DocumentTemplate()
    {
        Name = string.Empty;
        File = null!;
        Placeholders = [];
    }

    /// <summary>
    /// Gets the type of documents made from it.
    /// </summary>
    public Guid DocumentTypeId { get; private set; }

    /// <summary>
    /// Gets the type of documents (navigation).
    /// </summary>
    public DocumentType? DocumentType { get; private set; }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the stored file.
    /// </summary>
    public StoredFile File { get; private set; }

    /// <summary>
    /// Gets the places the file holds, each once: the keys as they are written, and whatever stands in braces but is no key.
    /// </summary>
    public IReadOnlyList<string> Placeholders { get; private set; }

    /// <summary>
    /// Gets a value indicating whether authors may choose it.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets who uploaded the file.
    /// </summary>
    public Guid UploadedById { get; private set; }

    /// <summary>
    /// Gets who uploaded the file (navigation).
    /// </summary>
    public Member? UploadedBy { get; private set; }

    /// <summary>
    /// Gets when the file was uploaded.
    /// </summary>
    public DateTimeOffset UploadedAt { get; private set; }

    /// <summary>
    /// Changes the name and whether authors may choose the template.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="isActive">Whether authors may choose it.</param>
    /// <exception cref="DomainException">The name is not acceptable.</exception>
    public void Update(string? name, bool isActive)
    {
        Name = Guard.Text(name, NameMaxLength, "Назва шаблону");
        IsActive = isActive;
    }

    /// <summary>
    /// Puts a new file in place of the former one. Documents made before keep their files until they are made anew.
    /// </summary>
    /// <param name="file">The stored file.</param>
    /// <param name="placeholders">The places the file holds.</param>
    /// <param name="userId">Who uploaded it.</param>
    /// <param name="moment">The current moment.</param>
    public void ReplaceFile(StoredFile file, IReadOnlyList<string> placeholders, Guid userId, DateTimeOffset moment)
    {
        File = file ?? throw new ArgumentNullException(nameof(file));
        Placeholders = placeholders ?? throw new ArgumentNullException(nameof(placeholders));
        UploadedById = userId;
        UploadedAt = moment;
    }

    /// <summary>
    /// Makes sure authors may make documents from the file as the type stands now.
    /// </summary>
    /// <param name="fields">The own fields of the type.</param>
    /// <exception cref="DomainException">The file holds places nothing fills in.</exception>
    public void EnsureUsable(IReadOnlyList<DocumentFieldDefinition> fields)
    {
        var unknown = TemplateFields.Unknown(Placeholders, fields);
        if (unknown.Count > 0)
        {
            throw new DomainException(TemplateFields.UnknownMessage(unknown));
        }
    }
}
