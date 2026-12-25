using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Letterheads.Queries.ListLetterheads;

/// <summary>
/// Every letterhead with the types that print on it, for whoever keeps the types.
/// </summary>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record ListLetterheadsQuery : IQuery<IReadOnlyList<LetterheadDto>>;
