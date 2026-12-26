using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Documents.Domain;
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

        // A stage skipped at the last sending is decided anew at the next one: the author edits the whole route.
        var route = document.WholeRoute();
        var signerIds = route.SelectMany(static s => s.Participants).Where(static p => p.IsPerson).Select(static p => p.UserId).ToList();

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

        // The people a position or a group led to are found anew when the document is sent: the author edits the address.
        var stages = route
            .Select(stage => new RouteStageEditDto([.. stage.Participants.Select(p => Describe(document, p, people)).OfType<RouteParticipantEditDto>()], stage.DaysLimit, StageConditionDto.Of(stage.Conditions)))
            .Where(static s => s.Participants.Count > 0)
            .ToList();
        return new DocumentEditModelDto(
            document.Id,
            document.RegistrationNumber,
            document.Title,
            document.Description,
            new DocumentTypeRefDto(document.DocumentTypeId, DocumentTypeNames.Display(document.DocumentType!.Name, document.DocumentType.IsBuiltIn)),
            document.Status,
            unit,
            SignatureProfileDto.Of(document),
            stages,
            new DocumentFileInfoDto(document.File.FileName, document.File.ContentType, document.File.Size, document.File.Sha256, document.File.IsPdf),
            [.. document.Signatures.Select(s => PlaceOf(document, s.StepUserId)).Distinct()],
            DocumentFieldValueDto.Of(document.Fields),
            [.. document.Tags.Select(static t => t.Tag).Order(StringComparer.CurrentCultureIgnoreCase)],
            CounterpartyRefDto.Of(document.Counterparties.Select(static c => c.Counterparty!)),
            document.TemplateId,
            document.BodyHtml,
            document.AwaitsFile,
            document.Revision);
    }

    /// <summary>
    /// A place of the route as the author edits it.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="place">The place.</param>
    /// <param name="people">The people known here.</param>
    /// <returns>The place, or <see langword="null"/> for a person nothing is known of here.</returns>
    private static RouteParticipantEditDto? Describe(Document document, RouteParticipant place, Dictionary<Guid, UserLookupItemDto> people)
    {
        if (place.Address is { } address)
        {
            return new RouteParticipantEditDto(null, place.Role, new RouteAddresseeDto(address.Kind, address.SourceId, address.RoleId, address.Name), null);
        }

        if (place.Invitee is { } invitee)
        {
            return new RouteParticipantEditDto(null, place.Role, null, InviteeEditDto.Of(document.InvitedSigners.First(i => i.Invitee == invitee)));
        }

        return people.TryGetValue(place.UserId, out var person) ? new RouteParticipantEditDto(person, place.Role, null, null) : null;
    }

    /// <summary>
    /// What the author sees in the place of a signer: a person found by a position or a group stands behind it.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="userId">The participant whose step is signed.</param>
    /// <returns>The participant, or the unit of the position or the group.</returns>
    private static Guid PlaceOf(Document document, Guid userId)
    {
        var addressId = document.Signers.FirstOrDefault(s => s.UserId == userId)?.AddressId;
        return document.Addresses.FirstOrDefault(a => a.Id == addressId)?.SourceId ?? userId;
    }
}
