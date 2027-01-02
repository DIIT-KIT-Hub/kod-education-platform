using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Queries.GetDocumentImport;

/// <summary>
/// Handles <see cref="GetDocumentImportQuery"/>.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="imports">Finds the import.</param>
/// <param name="desk">The document rules.</param>
internal sealed class GetDocumentImportHandler(OrganizationDbContext db, DocumentImports imports, DocumentService desk) : IRequestHandler<GetDocumentImportQuery, Result<DocumentImportDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentImportDto>> HandleAsync(GetDocumentImportQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await imports.FindAsync(request.Id, isTracked: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var import = found.Value;
        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstAsync(d => d.Id == import.DocumentId, cancellationToken);
        return new DocumentImportDto(
            new UserRefDto(import.ImportedById, import.ImportedBy!.FullName, import.ImportedBy.PhotoId),
            import.ImportedAt,
            import.CheckedAt,
            import.DocumentDate,
            import.Container.FileName,
            import.Container.Size,
            import.Container.Sha256,
            import.Format,
            await desk.MayManageAsync(document, cancellationToken),
            [.. import.Signatures.OrderBy(static s => s.Order).Select(static s => ImportedSignatureDto.Of(s))],
            EuropeanReportsDto.Of(import.EuropeanReports));
    }
}
