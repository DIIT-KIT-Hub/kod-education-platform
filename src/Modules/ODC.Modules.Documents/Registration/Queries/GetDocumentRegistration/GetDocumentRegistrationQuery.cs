using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.GetDocumentRegistration;

/// <summary>
/// The registration of a document the user sees.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentRegistrationQuery(Guid DocumentId) : IQuery<Result<DocumentRegistrationStateDto>>;
