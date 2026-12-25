using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.FindAppealDuplicates;

/// <summary>
/// Finds the appeals of the last year with the same applicant and the same subject, of those the user manages.
/// </summary>
/// <param name="ApplicantName">The name of the applicant.</param>
/// <param name="Subject">What the appeal is about.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record FindAppealDuplicatesQuery(string ApplicantName, string Subject) : IQuery<Result<IReadOnlyList<AppealDuplicateDto>>>;
