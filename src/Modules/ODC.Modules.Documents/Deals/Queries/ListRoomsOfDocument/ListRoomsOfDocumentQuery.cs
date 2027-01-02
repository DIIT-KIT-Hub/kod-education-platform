using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListRoomsOfDocument;

/// <summary>
/// The deal rooms a document lies in: those the user opens, and every one for whoever manages the document.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListRoomsOfDocumentQuery(Guid DocumentId) : IQuery<Result<IReadOnlyList<DocumentDealRoomDto>>>;
