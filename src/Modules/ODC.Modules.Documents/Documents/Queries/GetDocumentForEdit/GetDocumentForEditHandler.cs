using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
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
/// <param name="external">Describes the participants of other organizations.</param>
internal sealed class GetDocumentForEditHandler(
    OrganizationDbContext db,
    Catalog catalog,
    PositionDirectory directory,
    ICurrentUser currentUser,
    DocumentService desk,
    ExternalParticipants external) : IRequestHandler<GetDocumentForEditQuery, Result<DocumentEditModelDto>>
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

        var document = await db.FirstOrDefaultSplitAsync(db.Documents.AsNoTracking().Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.Tags).Include(static d => d.Counterparties).ThenInclude(static c => c.Counterparty).Include(static d => d.DocumentType), d => d.Id == id, cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (document.AuthorId != me || !currentUser.Has(Permissions.Documents.Create))
        {
            return Error.Forbidden(Texts.T("Змінювати документ може лише його автор."));
        }

        if (document.IsAnnex)
        {
            return DocumentPackages.InPackage();
        }

        if (!document.IsEditable)
        {
            return Error.Conflict(Texts.T("Змінювати можна лише чернетку або відхилений документ."));
        }

        var signerIds = document.Signers.Select(static s => s.UserId).ToList();

        // A participant of another organization is shown with their organization and without the e-mail, as the pickers show
        // them (audit finding OBJ-06).
        var known = await directory.FindAsync(db.Members.Where(u => signerIds.Contains(u.Id)), cancellationToken);
        var people = (await external.DescribeGuestsAsync(known, cancellationToken)).ToDictionary(static u => u.Id);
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
            new DocumentTypeRefDto(document.DocumentTypeId, DocumentTypeNames.Display(document.DocumentType!.Name, document.DocumentType.IsBuiltIn)),
            document.Status,
            unit,
            SignatureProfileDto.Of(document),
            [
                .. document.Signers
                    .Where(s => people.ContainsKey(s.UserId))
                    .OrderBy(static s => s.Order)
                    .GroupBy(static s => s.Stage)
                    .Select(stage => new RouteStageEditDto([.. stage.Select(s => new RouteParticipantEditDto(people[s.UserId], s.Role))], stage.First().DaysLimit)),
            ],
            new DocumentFileInfoDto(document.File.FileName, document.File.ContentType, document.File.Size, document.File.Sha256, document.File.IsPdf),
            [.. document.Signatures.Select(static s => s.UserId).Distinct()],
            DocumentFieldValueDto.Of(document.Fields),
            [.. document.Tags.Select(static t => t.Tag).Order(StringComparer.CurrentCultureIgnoreCase)],
            CounterpartyRefDto.Of(document.Counterparties.Select(static c => c.Counterparty!)),
            document.TemplateId,
            document.BodyHtml,
            document.AwaitsFile);
    }
}
