namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// What one organization adds to the figures of the home page: the registry of documents shows one organization, so a
/// figure leads to an organization that holds some of what it counts.
/// </summary>
/// <param name="OrganizationId">The organization.</param>
/// <param name="OrganizationCode">Its code (its pages are at <c>/o/{code}/…</c>).</param>
/// <param name="AwaitingMyDecision">The number of documents waiting for the user's signature, approval or acknowledgement there.</param>
/// <param name="MyDrafts">The number of the user's drafts there.</param>
/// <param name="MyInSigning">The number of the user's documents on signing routes there.</param>
/// <param name="SignedThisMonth">The number of documents the user signed there this month.</param>
/// <param name="FilesSignedThisMonth">The number of signatures of the file signing tool the user kept there this month.</param>
/// <param name="ResolutionsToDo">The number of resolutions there that wait for the user's report.</param>
/// <param name="ExpiringContracts">The contracts there the user is responsible for that end soon.</param>
public sealed record DashboardOrganizationDto(
    Guid OrganizationId,
    string OrganizationCode,
    int AwaitingMyDecision,
    int MyDrafts,
    int MyInSigning,
    int SignedThisMonth,
    int FilesSignedThisMonth,
    int ResolutionsToDo,
    int ExpiringContracts);
