using System.ComponentModel.DataAnnotations;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;

/// <summary>
/// The filed documents whose stored files failed a check or, with a number of months, those whose signatures lose their
/// verifiability within them. Sorted by <c>title</c>, <c>number</c>, <c>case</c>, <c>failure</c>, <c>failed</c>,
/// <c>until</c> or <c>checked</c> when asked.
/// </summary>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
public sealed record ListIntegrityChecksQuery : PageRequest, IQuery<IntegrityReportDto>
{
    /// <summary>
    /// The longest period ahead, in months.
    /// </summary>
    public const int MaxMonths = 120;

    /// <summary>
    /// Gets the number of months ahead; the failed checks when it is not given.
    /// </summary>
    [Display(Name = "Кількість місяців")]
    [Range(1, MaxMonths)]
    public int? Months { get; init; }
}
