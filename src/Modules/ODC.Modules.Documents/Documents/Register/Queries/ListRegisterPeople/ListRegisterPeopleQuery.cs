using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Register.Queries.ListRegisterPeople;

/// <summary>
/// The authors and participants of the documents the user sees, found by a part of the name (at least two letters) or by
/// the identifier a saved address of the register names. A guest is offered nobody.
/// </summary>
/// <param name="Term">The search text.</param>
/// <param name="PersonId">The person.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListRegisterPeopleQuery(string? Term, Guid? PersonId = null) : IQuery<IReadOnlyList<DocumentPersonDto>>;
