using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// Active users to add to a route (at least two letters of a name or e-mail).
/// </summary>
/// <param name="Term">The search text.</param>
/// <param name="Role">What the route would ask of them: a person of another organization is found when they may do it in theirs.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ListSignerOptionsQuery(string Term, ParticipantRole Role = ParticipantRole.Sign) : IQuery<IReadOnlyList<UserLookupItemDto>>;
