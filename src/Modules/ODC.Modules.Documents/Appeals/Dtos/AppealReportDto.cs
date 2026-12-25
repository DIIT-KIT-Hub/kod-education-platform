namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// The appeals registered within a period, counted. It is no form of the state statistics.
/// </summary>
/// <param name="From">The first Kyiv day of the registration.</param>
/// <param name="To">The last one.</param>
/// <param name="Total">All of them.</param>
/// <param name="Collective">How many are collective.</param>
/// <param name="Repeated">How many are repeated.</param>
/// <param name="Sections">The sections.</param>
public sealed record AppealReportDto(DateOnly From, DateOnly To, AppealReportRowDto Total, int Collective, int Repeated, IReadOnlyList<AppealReportSectionDto> Sections);
