using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Services;

/// <summary>
/// What the slices of the templates share: the check of an uploaded file, the save with its audit entry and the template a
/// document may take.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="lane">The server's places for reading and converting files.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DocumentTemplateService(OrganizationDbContext db, IFileStorage storage, ConversionLane lane, IAuditLogger audit)
{
    /// <summary>
    /// The folder of the templates in the private storage.
    /// </summary>
    public const string Category = "templates";

    /// <summary>
    /// The largest file (5 MB).
    /// </summary>
    public const long MaxFileSize = 5L * 1024 * 1024;

    /// <summary>
    /// The largest request with a file.
    /// </summary>
    public const long MaxRequestSize = MaxFileSize + UploadRequestLimits.FormWithText;

    /// <summary>
    /// The error code of a name another template has.
    /// </summary>
    public const string TakenErrorCode = "document_template_taken";

    /// <summary>
    /// The error code of a deletion of a template documents were made from.
    /// </summary>
    public const string InUseErrorCode = "document_template_in_use";

    /// <summary>
    /// The only type of the files.
    /// </summary>
    public const string Extension = ".docx";

    /// <summary>
    /// The error of a template that does not exist in this organization's database.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Шаблон не знайдено."));

    /// <summary>
    /// The error of a deletion of a template documents were made from.
    /// </summary>
    /// <returns>The refusal.</returns>
    public static Error InUse() => Error.Conflict(Texts.T("За цим шаблоном уже створено документи, тому його не можна видалити. Зробіть його неактивним, щоб автори його не обирали."), InUseErrorCode);

    /// <summary>
    /// The cheap checks of an uploaded file, made before the malware scan: its type, size and first bytes. Nothing in it is
    /// unpacked or parsed.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static async Task<Error?> CheckFileAsync(FileUpload file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!file.FileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation(Texts.T("Шаблоном може бути лише файл Word у форматі .docx."));
        }

        if (file.Length > MaxFileSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", MaxFileSize / 1024 / 1024));
        }

        return await FileSignatures.MatchesAsync(file.Content, file.FileName, cancellationToken) ? null : FileSignatures.Mismatch(file.FileName);
    }

    /// <summary>
    /// Unpacks an uploaded file and lists its places, only once <see cref="CheckFileAsync"/> passed it and the scanner found
    /// no malware in it. The stream is back at its beginning afterwards.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The places, or the refusal.</returns>
    public async Task<Result<List<string>>> InspectAsync(FileUpload file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        using var turn = await lane.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return ConversionLane.Busy();
        }

        var start = file.Content.Position;
        var content = new byte[file.Length];
        await file.Content.ReadExactlyAsync(content, cancellationToken);
        file.Content.Position = start;
        try
        {
            return TemplateFiller.FindPlaceholders(DocxPackage.Read(content));
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }
    }

    /// <summary>
    /// Finds the template an author chose for a document of a type: an active one, or the one the document has already.
    /// </summary>
    /// <param name="id">The template.</param>
    /// <param name="typeId">The type of the document.</param>
    /// <param name="current">The template of the document, for one that exists.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckForDocumentAsync(Guid id, Guid typeId, Guid? current, CancellationToken cancellationToken)
    {
        var template = await db.DocumentTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (template is null || !(template.IsActive || template.Id == current))
        {
            return Error.Validation(Texts.T("Оберіть шаблон зі списку."));
        }

        return template.DocumentTypeId == typeId ? null : Error.Validation(Texts.T("Обраний шаблон призначений для іншого виду документа. Оберіть шаблон цього виду."));
    }

    /// <summary>
    /// Whether documents were made from a template.
    /// </summary>
    /// <param name="id">The template.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether at least one was.</returns>
    public Task<bool> IsUsedAsync(Guid id, CancellationToken cancellationToken) => db.Documents.AnyAsync(d => d.TemplateId == id, cancellationToken);

    /// <summary>
    /// Saves the change with its audit entry; a name another request took meanwhile is refused like one taken before.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(DocumentTemplate template, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);
        audit.Add(auditAction, nameof(DocumentTemplate), template.Id.ToString(), $"«{template.Name}»: {template.File.FileName}");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentTemplateConfiguration.NameIndex))
        {
            return Taken();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception) && db.Entry(template).State == EntityState.Deleted)
        {
            // A document was made from it between the check and the deletion.
            return InUse();
        }
    }

    /// <summary>
    /// Whether another template has a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="id">The template that may have it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckNameAsync(string? name, Guid? id, CancellationToken cancellationToken)
    {
        var wanted = name?.Trim() ?? string.Empty;
        return await db.DocumentTemplates.AnyAsync(t => t.Name == wanted && t.Id != id, cancellationToken) ? Taken() : null;
    }

    /// <summary>
    /// Deletes a stored file no template has: one whose save did not succeed, or a former one. When the check itself fails the
    /// file stays: a stray file is unreachable, a template without its file is broken.
    /// </summary>
    /// <param name="storageKey">The key of the file.</param>
    /// <returns>A task.</returns>
    public async Task DeleteUnusedFileAsync(string storageKey)
    {
        try
        {
            if (await db.DocumentTemplates.AnyAsync(t => t.File.StorageKey == storageKey, CancellationToken.None))
            {
                return;
            }
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            return;
        }

        await storage.DeleteAsync(storageKey, CancellationToken.None);
    }

    /// <summary>
    /// The error of a name another template has.
    /// </summary>
    /// <returns>The conflict.</returns>
    private static Error Taken() => Error.Conflict(Texts.T("Шаблон із такою назвою вже є. Вкажіть іншу."), TakenErrorCode);
}
