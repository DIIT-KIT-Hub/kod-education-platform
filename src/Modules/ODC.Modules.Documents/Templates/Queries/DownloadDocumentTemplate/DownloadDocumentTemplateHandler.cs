using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Queries.DownloadDocumentTemplate;

/// <summary>
/// Opens the file of the template.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private file storage.</param>
internal sealed class DownloadDocumentTemplateHandler(OrganizationDbContext db, IFileStorage storage) : IRequestHandler<DownloadDocumentTemplateQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(DownloadDocumentTemplateQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var template = await db.DocumentTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (template is null)
        {
            return DocumentTemplateService.NotFound();
        }

        var stream = await storage.OpenReadAsync(template.File.StorageKey, cancellationToken);
        return new DownloadableFile(stream, template.File.FileName, template.File.ContentType);
    }
}
