using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// What one organization adds to the home page.
/// </summary>
/// <param name="Awaiting">The newest documents waiting for the user there.</param>
/// <param name="AwaitingCount">How many wait there.</param>
/// <param name="Drafts">The user's drafts there.</param>
/// <param name="InSigning">The user's documents on signing routes there.</param>
/// <param name="SignedThisMonth">The documents the user signed there this month.</param>
/// <param name="FilesSignedThisMonth">The verified signatures of the file signing tool the user kept there this month.</param>
/// <param name="ResolutionsToDo">The resolutions there that wait for the user's report.</param>
/// <param name="ExpiringContracts">The contracts there the user is responsible for that end soon.</param>
internal sealed record DashboardFigures(IReadOnlyList<DocumentListItemDto> Awaiting, int AwaitingCount, int Drafts, int InSigning, int SignedThisMonth, int FilesSignedThisMonth, int ResolutionsToDo, int ExpiringContracts);
