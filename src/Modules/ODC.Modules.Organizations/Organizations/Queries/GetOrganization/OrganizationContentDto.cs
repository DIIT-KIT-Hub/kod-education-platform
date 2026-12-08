namespace ODC.Modules.Organizations.Organizations.Queries.GetOrganization;

/// <summary>
/// What the database of an organization holds.
/// </summary>
/// <param name="Units">The units of its structure (the organization itself included).</param>
/// <param name="Documents">All its documents.</param>
/// <param name="DocumentsByStatus">Its documents by status (the status name → how many).</param>
/// <param name="News">Its news.</param>
/// <param name="Chats">Its chats.</param>
/// <param name="SignedFiles">The signatures of the file signing tool its people keep here, verified by the server.</param>
/// <param name="ActiveLast30Days">Its people who signed in during the last 30 days.</param>
/// <param name="AwaitingActivation">Its people who have not activated their accounts yet.</param>
/// <param name="Blocked">Its blocked people.</param>
/// <param name="LastActivityAt">The newest entry of its audit trail.</param>
public sealed record OrganizationContentDto(
    int Units,
    int Documents,
    Dictionary<string, int> DocumentsByStatus,
    int News,
    int Chats,
    int SignedFiles,
    int ActiveLast30Days,
    int AwaitingActivation,
    int Blocked,
    DateTimeOffset? LastActivityAt);
