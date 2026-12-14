using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Queries.DownloadTaxNumberEvidence;

/// <summary>
/// The signature file of one confirmation of an account's taxpayer number (review R2-V03: an enveloped CAdES holding
/// the statement, to be checked again anywhere), for a platform administrator. Audited in the platform's trail.
/// </summary>
/// <param name="UserId">The account.</param>
/// <param name="Id">The evidence.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record GetTaxNumberEvidenceSignatureQuery(Guid UserId, Guid Id) : IQuery<Result<DownloadableFile>>;
