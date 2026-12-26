using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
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
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Commands.UpdateDocumentTemplate;

/// <summary>
/// Changes the template; a new file is checked like the first one, and the former one is deleted once the change is saved.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="templates">The shared rules of the templates.</param>
/// <param name="files">The space of the files.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="scan">Looks for malware in a new file.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class UpdateDocumentTemplateHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentTemplateService templates,
    DocumentFiles files,
    IFileStorage storage,
    UploadScan scan,
    TimeProvider timeProvider) : IRequestHandler<UpdateDocumentTemplateCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateDocumentTemplateCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var template = await db.DocumentTemplates.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (template is null)
        {
            return DocumentTemplateService.NotFound();
        }

        if (await templates.CheckNameAsync(request.Name, template.Id, cancellationToken) is { } taken)
        {
            return taken;
        }

        if (request.File is { } offered && await DocumentTemplateService.CheckFileAsync(offered, cancellationToken) is { } unfit)
        {
            return unfit;
        }

        var reserved = await files.ReserveAsync(me, request.File, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        StoredFile? newFile = null;
        IReadOnlyList<string> placeholders = [];
        if (request.File is { } upload)
        {
            if (await scan.RefuseAsync(upload, "document template", AuditTrail.Organization, cancellationToken) is { } refused)
            {
                return refused;
            }

            // Only a scanned file is unpacked and parsed.
            var inspected = await templates.InspectAsync(upload, cancellationToken);
            if (!inspected.IsSuccess)
            {
                return inspected.Error;
            }

            placeholders = inspected.Value;

            var blob = await storage.SaveAsync(upload.Content, DocumentTemplateService.Category, DocumentTemplateService.MaxFileSize, cancellationToken);
            newFile = new StoredFile(upload.FileName, DocumentFileRules.DocumentTypes[DocumentTemplateService.Extension], blob.Size, blob.Sha256, blob.StorageKey);
        }

        var formerKey = template.File.StorageKey;
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync(() =>
            {
                template.Update(request.Name, request.IsActive);
                if (newFile is not null)
                {
                    template.ReplaceFile(newFile, placeholders, me, timeProvider.GetUtcNow());
                }

                return templates.SaveAsync(template, AuditActions.DocumentTemplateUpdated, cancellationToken);
            });
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            if (newFile is not null)
            {
                await templates.DeleteUnusedFileAsync(saved ? formerKey : newFile.StorageKey);
            }
        }
    }
}
