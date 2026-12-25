using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ListSealUsers;

/// <summary>
/// The people the journal names, to filter it by.
/// </summary>
[RequirePermission(Permissions.Documents.Seal, Permissions.Audit.View)]
public sealed record ListSealUsersQuery : IQuery<IReadOnlyList<DocumentPersonDto>>;
