using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Registration.Queries.ListAwaitingRegistration;

/// <summary>
/// Reads the page, the document that waits longest first unless the person sorts it by another column.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Whose documents the user registers.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class ListAwaitingRegistrationHandler(OrganizationDbContext db, RegistrationDesk desk, DocumentVisibility visibility)
    : IRequestHandler<ListAwaitingRegistrationQuery, PagedResult<AwaitingRegistrationDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<AwaitingRegistrationDto>> HandleAsync(ListAwaitingRegistrationQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var scope = await desk.GetScopeAsync(cancellationToken);
        var waiting = db.Documents.AsNoTracking()
            .Where(static d => d.RegistrationNumber == null && d.PackageId == null && (d.Status == DocumentStatus.Signed || d.Status == DocumentStatus.Approved));
        if (scope.Units is { } units)
        {
            var allowed = units.ToList();
            waiting = waiting.Where(d => allowed.Contains(d.OrganizationUnitId));
        }

        if (request.Paging.Search is { } search)
        {
            var term = SearchPattern.Containing(search);
            waiting = waiting.Where(d => EF.Functions.ILike(d.Title, term, SearchPattern.Escape));
        }

        var visible = await visibility.FilterVisibleAsync(waiting, cancellationToken);
        return await Sort(visible, request.Paging)
            .ToPagedResultAsync(
                static rows => rows.Select(static d => new AwaitingRegistrationDto(
                    d.Id,
                    d.Title,
                    DocumentTypeNames.Display(d.DocumentType!.Name, d.DocumentType.IsBuiltIn),
                    d.OrganizationUnit!.Name,
                    d.Flow,
                    d.CompletedAt)),
                request.Paging,
                cancellationToken);
    }

    /// <summary>
    /// The order of the list: by a column the person chose, else the document that waits longest first.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="paging">The sort key and the direction.</param>
    /// <returns>The ordered query.</returns>
    private static IOrderedQueryable<Document> Sort(IQueryable<Document> documents, PageRequest paging)
        => (paging.SortBy switch
        {
            "title" => documents.OrderByDirection(static d => d.Title, paging.IsDescending),
            "unit" => documents.OrderByDirection(static d => d.OrganizationUnit!.Name, paging.IsDescending),
            "completed" => documents.OrderByDirection(static d => d.CompletedAt, paging.IsDescending),
            _ => documents.OrderBy(static d => d.CompletedAt),
        }).ThenById();
}
