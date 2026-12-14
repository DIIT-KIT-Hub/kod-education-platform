using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Queries.ListTaxNumberEvidence;

/// <summary>
/// The evidence of the taxpayer numbers an account confirmed (review R2-V03): the statements its owner signed, for a
/// platform administrator resolving who holds a number. Reading them is audited in the platform's trail.
/// </summary>
/// <param name="UserId">The account.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record ListTaxNumberEvidenceQuery(Guid UserId) : IQuery<Result<IReadOnlyList<TaxNumberEvidenceDto>>>;
