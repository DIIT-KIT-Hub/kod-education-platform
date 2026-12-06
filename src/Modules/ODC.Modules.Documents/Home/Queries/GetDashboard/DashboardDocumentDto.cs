using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// A document of the home page with the organization it lives in (the home page gathers the documents waiting for the
/// user from all their organizations).
/// </summary>
/// <param name="Document">The document.</param>
/// <param name="OrganizationId">Its organization.</param>
/// <param name="OrganizationCode">The code of its organization (its page is at <c>/o/{code}/documents/{id}</c>).</param>
public sealed record DashboardDocumentDto(DocumentListItemDto Document, Guid OrganizationId, string OrganizationCode);
