using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Commands.CreateDocumentTemplate;

/// <summary>
/// Checks the file, stores it and saves the template. A stored file is deleted again when the template could not be saved.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="templates">The shared rules of the templates.</param>
/// <param name="files">The space of the files.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateDocumentTemplateHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentTemplateService templates,
    DocumentFiles files,
    IFileStorage storage,
    UploadScan scan,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<CreateDocumentTemplateCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateDocumentTemplateCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!await db.DocumentTypes.AnyAsync(t => t.Id == request.TypeId, cancellationToken))
        {
            return Error.Validation(Texts.T("Оберіть вид документа зі списку."));
        }

        if (await CheckRoomAsync(request.TypeId, cancellationToken) is { } full)
        {
            return full;
        }

        if (await templates.CheckNameAsync(request.Name, null, cancellationToken) is { } taken)
        {
            return taken;
        }

        if (await DocumentTemplateService.CheckFileAsync(request.File, cancellationToken) is { } unfit)
        {
            return unfit;
        }

        var reserved = await files.ReserveAsync(me, request.File, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        if (await scan.RefuseAsync(request.File, "document template", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        // Only a scanned file is unpacked and parsed.
        var inspected = await templates.InspectAsync(request.File, cancellationToken);
        if (!inspected.IsSuccess)
        {
            return inspected.Error;
        }

        var blob = await storage.SaveAsync(request.File.Content, DocumentTemplateService.Category, DocumentTemplateService.MaxFileSize, cancellationToken);
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
                db,
                async ct =>
                {
                    // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                    db.DiscardChanges();
                    audit.Discard();

                    // Others may have added theirs while the file was scanned and stored: counted again, now one at a time.
                    await CountLimits.LockAsync(db, "document-templates", request.TypeId, ct);
                    if (await CheckRoomAsync(request.TypeId, ct) is { } filled)
                    {
                        return filled;
                    }

                    var file = new StoredFile(request.File.FileName, DocumentFileRules.DocumentTypes[DocumentTemplateService.Extension], blob.Size, blob.Sha256, blob.StorageKey);
                    var template = new DocumentTemplate(request.TypeId, request.Name, file, inspected.Value, me, timeProvider.GetUtcNow());
                    db.DocumentTemplates.Add(template);
                    var stored = await templates.SaveAsync(template, AuditActions.DocumentTemplateCreated, ct);
                    return stored.IsSuccess ? template.Id : stored.Error;
                },
                async (created, ct) => created.IsSuccess && await db.DocumentTemplates.AnyAsync(t => t.Id == created.Value, ct),
                cancellationToken));
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            if (!saved)
            {
                await templates.DeleteUnusedFileAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// Refuses one template more than a type takes.
    /// </summary>
    /// <param name="typeId">The type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    private async Task<Error?> CheckRoomAsync(Guid typeId, CancellationToken cancellationToken)
        => await db.DocumentTemplates.CountAsync(t => t.DocumentTypeId == typeId, cancellationToken) >= DocumentTemplate.MaxPerType
            ? Error.Validation(Texts.T("Вид документа може мати не більше {0} шаблонів. Видаліть непотрібні, щоб додати новий.", DocumentTemplate.MaxPerType), "document_template_limit")
            : null;
}
