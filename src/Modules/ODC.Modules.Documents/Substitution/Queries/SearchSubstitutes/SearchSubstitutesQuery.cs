using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Substitution.Queries.SearchSubstitutes;

/// <summary>
/// Finds who may stand in for a person.
/// </summary>
/// <param name="MemberId">The person.</param>
/// <param name="Term">A part of the name.</param>
[NoPermission("For one's own absence; for somebody else's users.manage is needed where they work (AbsenceDesk, checked in the handler).")]
public sealed record SearchSubstitutesQuery(Guid MemberId, string? Term) : IQuery<Result<IReadOnlyList<UserLookupItemDto>>>;
