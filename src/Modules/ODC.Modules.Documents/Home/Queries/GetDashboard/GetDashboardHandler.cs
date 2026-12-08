using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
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
/// <param name="news">Lists news.</param>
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
        int awaitingCount = 0, drafts = 0, inSigning = 0, signedThisMonth = 0, filesSignedThisMonth = 0;

        if (currentUser.Id is { } me && currentUser.Has(Permissions.Documents.View))
        {
            var now = timeProvider.GetUtcNow();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, KyivTime.Zone).DateTime);
            var monthStart = KyivTime.StartOfDay(new DateOnly(today.Year, today.Month, 1));
            var parts = await across.ReadInAsync(
                me,
                async services =>
                {
                    var documents = services.GetRequiredService<IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>>>();
                    var page = await documents.HandleAsync(new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe, PageSize = 5 }, cancellationToken);
                    var db = services.GetRequiredService<OrganizationDbContext>();
                    var visible = await services.GetRequiredService<DocumentVisibility>().FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
                    var mine = visible.Where(d => d.AuthorId == me);
                    return new DashboardFigures(
                        page.IsSuccess ? page.Value.Items : [],
                        page.IsSuccess ? page.Value.TotalCount : 0,
                        await mine.CountAsync(static d => d.Status == DocumentStatus.Draft, cancellationToken),
                        await mine.CountAsync(static d => d.Status == DocumentStatus.InSigning, cancellationToken),
                        await visible
                            .CountAsync(d => d.Signers.Any(s => s.UserId == me && s.Status == SignerStatus.Signed && s.DecidedAt >= monthStart), cancellationToken),
                        await db.SignedFiles.AsNoTracking().CountAsync(f => f.OwnerId == me && f.CreatedAt >= monthStart && f.Check != null, cancellationToken));
                },
                cancellationToken);

            awaiting.AddRange(parts
                .SelectMany(static p => p.Value.Awaiting.Select(d => new DashboardDocumentDto(d, p.Organization.Id, p.Organization.Code)))
                .OrderByDescending(static d => d.Document.CreatedAt)
                .Take(5));
            awaitingCount = parts.Sum(static p => p.Value.AwaitingCount);
            drafts = parts.Sum(static p => p.Value.Drafts);
            inSigning = parts.Sum(static p => p.Value.InSigning);
            signedThisMonth = parts.Sum(static p => p.Value.SignedThisMonth);
            filesSignedThisMonth = parts.Sum(static p => p.Value.FilesSignedThisMonth);
        }

        var latestNews = currentUser.Has(Permissions.News.View)
            ? await news.HandleAsync(new ListNewsQuery { PageSize = 3 }, cancellationToken)
            : null;

        return new DashboardSummaryDto(
            awaitingCount,
            drafts,
            inSigning,
            signedThisMonth,
            filesSignedThisMonth,
            awaiting,
            latestNews is { IsSuccess: true } ? latestNews.Value.Items : []);
    }
}
