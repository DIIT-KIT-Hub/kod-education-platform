using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// Reads a draft or rejected document of its author.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (which unit types are organizations).</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
internal sealed class GetDocumentForEditHandler(OrganizationDbContext db, Catalog catalog, PositionDirectory directory, ICurrentUser currentUser, DocumentService desk) : IRequestHandler<GetDocumentForEditQuery, Result<DocumentEditModelDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentEditModelDto>> HandleAsync(GetDocumentForEditQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var document = await db.Documents
            .AsNoTracking()
            .Include(static d => d.Signers)
            .Include(static d => d.Signatures)
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (document.AuthorId != me || !currentUser.Has(Permissions.Documents.Create))
        {
            return Error.Forbidden(Texts.T("Змінювати документ може лише його автор."));
        }

        if (!document.IsEditable)
        {
            return Error.Conflict(Texts.T("Змінювати можна лише чернетку або відхилений документ."));
        }

        var signerIds = document.Signers.OrderBy(static s => s.Order).Select(static s => s.UserId).ToList();
        var people = (await directory.FindAsync(db.Members.Where(u => signerIds.Contains(u.Id)), cancellationToken)).ToDictionary(static u => u.Id);
        var organizationTypes = await catalog.GetOrganizationTypeIdsAsync(cancellationToken);
        var unit = await db.OrganizationUnits
            .AsNoTracking()
            .Where(u => u.Id == document.OrganizationUnitId)
            .Select(u => new UnitOptionDto(u.Id, u.Name, u.Code, organizationTypes.Contains(u.TypeId), 0))
            .FirstAsync(cancellationToken);

        return new DocumentEditModelDto(
            document.Id,
            document.RegistrationNumber,
            document.Title,
            document.Description,
            document.Kind,
            document.Status,
            unit,
            document.SigningMode,
            SignatureProfileDto.Of(document),
            [.. signerIds.Where(people.ContainsKey).Select(signerId => people[signerId])],
            new DocumentFileInfoDto(document.File.FileName, document.File.ContentType, document.File.Size, document.File.Sha256, document.File.IsPdf),
            [.. document.Signatures.Select(static s => s.UserId).Distinct()]);
    }
}
