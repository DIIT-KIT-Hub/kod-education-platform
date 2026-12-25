using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// Builds the summary.
/// </summary>
/// <param name="across">Reads the user's organizations.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="news">Lists the cabinet's news.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetDashboardHandler(
    IAcrossOrganizations across,
    ICurrentUser currentUser,
    IRequestHandler<ListNewsQuery, Result<PagedResult<NewsListItemDto>>> news,
    TimeProvider timeProvider) : IRequestHandler<GetDashboardQuery, DashboardSummaryDto>
{
    /// <inheritdoc />
    public async Task<DashboardSummaryDto> HandleAsync(GetDashboardQuery request, CancellationToken cancellationToken)
    {
        var awaiting = new List<DashboardDocumentDto>();
        var organizations = new List<DashboardOrganizationDto>();

        if (currentUser.Id is { } me && currentUser.Has(Permissions.Documents.View))
        {
            var monthStart = KyivTime.StartOfMonth(timeProvider.GetUtcNow());
            var parts = await across.ReadInAsync(
                me,
                async services =>
                {
                    var documents = services.GetRequiredService<IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>>>();
                    var page = await documents.HandleAsync(new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe, SortBy = "due", PageSize = 5 }, cancellationToken);
                    var db = services.GetRequiredService<OrganizationDbContext>();

                    // A document with annexes counts once, as it is one task.
                    var visible = await services.GetRequiredService<DocumentVisibility>().FilterVisibleAsync(db.Documents.AsNoTracking().Where(static d => d.PackageId == null), cancellationToken);
                    var mine = visible.Where(d => d.AuthorId == me);
                    var resolutions = await services.GetRequiredService<ResolutionRegister>().FindAsync(ResolutionListScope.Assigned, ResolutionListState.ToDo, null, cancellationToken);

                    // Only one's own contracts: the register shows the others.
                    var contracts = services.GetRequiredService<ContractRegister>();
                    var kept = (await contracts.GetVisibleAsync(cancellationToken)).Where(t => t.ResponsibleId == me);
                    return new DashboardFigures(
                        page.IsSuccess ? page.Value.Items : [],
                        page.IsSuccess ? page.Value.TotalCount : 0,
                        await mine.CountAsync(static d => d.Status == DocumentStatus.Draft, cancellationToken),
                        await mine.CountAsync(static d => d.Status == DocumentStatus.InSigning, cancellationToken),
                        await visible
                            .Where(static d => d.AnnulledAt == null)
                            .CountAsync(d => d.Signers.Any(s => (s.ActedById ?? s.UserId) == me && s.Status == SignerStatus.Signed && s.DecidedAt >= monthStart), cancellationToken),
                        await db.SignedFiles.AsNoTracking().CountAsync(f => f.OwnerId == me && f.CreatedAt >= monthStart && f.Check != null, cancellationToken),
                        await resolutions.CountAsync(cancellationToken),
                        await contracts.In(kept, ContractState.Expiring).CountAsync(cancellationToken));
                },
                cancellationToken);

            awaiting.AddRange(parts
                .SelectMany(static p => p.Value.Awaiting.Select(d => new DashboardDocumentDto(d, p.Organization.Id, p.Organization.Code)))
                .OrderBy(static d => d.Document.DueAt ?? d.Document.Acquaintance?.DueAt ?? DateTimeOffset.MaxValue)
                .ThenByDescending(static d => d.Document.CreatedAt)
                .Take(5));
            organizations.AddRange(parts.Select(static p => new DashboardOrganizationDto(
                p.Organization.Id,
                p.Organization.Code,
                p.Value.AwaitingCount,
                p.Value.Drafts,
                p.Value.InSigning,
                p.Value.SignedThisMonth,
                p.Value.FilesSignedThisMonth,
                p.Value.ResolutionsToDo,
                p.Value.ExpiringContracts)));
        }

        var latestNews = await news.HandleAsync(new ListNewsQuery { PageSize = 3 }, cancellationToken);

        return new DashboardSummaryDto(
            organizations.Sum(static o => o.AwaitingMyDecision),
            organizations.Sum(static o => o.MyDrafts),
            organizations.Sum(static o => o.MyInSigning),
            organizations.Sum(static o => o.SignedThisMonth),
            organizations.Sum(static o => o.FilesSignedThisMonth),
            organizations.Sum(static o => o.ResolutionsToDo),
            awaiting,
            latestNews.IsSuccess ? latestNews.Value.Items : [],
            organizations,
            organizations.Sum(static o => o.ExpiringContracts));
    }
}
