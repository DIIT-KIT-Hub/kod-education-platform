using ODC.Modules.Communication.Contracts.Dtos;

namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// Data of the home page. The documents and their counts come from every organization the user works in or takes part
/// in; the news are the cabinet's own, the same for everyone.
/// </summary>
/// <param name="AwaitingMyDecision">The number of documents waiting for the user's signature, approval or acknowledgement.</param>
/// <param name="MyDrafts">The number of the user's drafts.</param>
/// <param name="MyInSigning">The number of the user's documents on signing routes.</param>
/// <param name="SignedThisMonth">The number of documents the user signed this month.</param>
/// <param name="FilesSignedThisMonth">
/// The number of signatures of the file signing tool the user kept in the cabinet this month (verified by the server;
/// what was signed and only downloaded is not known to the server).
/// </param>
/// <param name="ResolutionsToDo">The number of resolutions that wait for the user's report.</param>
/// <param name="Awaiting">The documents waiting for the user's signature, approval or acknowledgement: the closest deadline
/// first, then the newest ones without a deadline.</param>
/// <param name="LatestNews">The latest published news.</param>
/// <param name="Organizations">What each of those organizations adds to the figures, in the order of the user's organizations.</param>
/// <param name="ExpiringContracts">The number of contracts the user is responsible for that end soon, or whose prolongation may soon no longer be refused.</param>
public sealed record DashboardSummaryDto(
    int AwaitingMyDecision,
    int MyDrafts,
    int MyInSigning,
    int SignedThisMonth,
    int FilesSignedThisMonth,
    int ResolutionsToDo,
    IReadOnlyList<DashboardDocumentDto> Awaiting,
    IReadOnlyList<NewsListItemDto> LatestNews,
    IReadOnlyList<DashboardOrganizationDto> Organizations,
    int ExpiringContracts);
