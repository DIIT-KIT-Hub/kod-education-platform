namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// The line of the nomenclature a case is made by.
/// </summary>
/// <param name="Index">The index, unique in its year.</param>
/// <param name="Title">The title.</param>
/// <param name="OrganizationUnitId">The unit that keeps the case.</param>
/// <param name="Retention">How long its documents are kept.</param>
/// <param name="ScheduleReference">The article of the schedule of documents the period is taken from.</param>
/// <param name="Notes">Notes.</param>
public sealed record CaseFileDetails(string Index, string Title, Guid OrganizationUnitId, CaseRetention Retention, string? ScheduleReference, string? Notes);
