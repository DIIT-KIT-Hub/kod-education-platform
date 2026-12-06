using ODC.Modules.Communication.Contracts.Dtos;

namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// Data of the home page. The documents and their counts come from every organization the user works in or takes part
/// in; the news from the organization of the request.
/// </summary>
/// <param name="AwaitingMyDecision">The number of documents waiting for the user's signature.</param>
/// <param name="MyDrafts">The number of the user's drafts.</param>
/// <param name="MyInSigning">The number of the user's documents on signing routes.</param>
/// <param name="SignedThisMonth">The number of documents the user signed this month.</param>
/// <param name="FilesSignedThisMonth">The number of files the user signed with the file signing tool this month (and keeps).</param>
/// <param name="Awaiting">The newest documents waiting for the user's signature.</param>
/// <param name="LatestNews">The latest published news.</param>
public sealed record DashboardSummaryDto(
    int AwaitingMyDecision,
    int MyDrafts,
    int MyInSigning,
    int SignedThisMonth,
    int FilesSignedThisMonth,
    IReadOnlyList<DashboardDocumentDto> Awaiting,
    IReadOnlyList<NewsListItemDto> LatestNews);
