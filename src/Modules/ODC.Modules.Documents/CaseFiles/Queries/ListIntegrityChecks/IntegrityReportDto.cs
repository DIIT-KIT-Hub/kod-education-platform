using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;

/// <summary>
/// The report of long-term keeping.
/// </summary>
/// <param name="IsEnabled">Whether the server checks the stored files regularly.</param>
/// <param name="IntervalDays">How many days pass between two checks of a document.</param>
/// <param name="Documents">The documents.</param>
public sealed record IntegrityReportDto(bool IsEnabled, int IntervalDays, PagedResult<IntegrityItemDto> Documents);
