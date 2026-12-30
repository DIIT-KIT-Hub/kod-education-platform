using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;

/// <summary>
/// Body of <c>POST /api/v1/counterparties/exports</c>: the filters never travel in an address.
/// </summary>
/// <param name="Format">The file format.</param>
/// <param name="Search">A part of a name or of the public code.</param>
/// <param name="Kind">The kind filter.</param>
/// <param name="IsActive">The state filter.</param>
public sealed record CounterpartyExportRequestDto(
    [Display(Name = "Формат файлу")][Required] ReportFormat? Format,
    [Display(Name = "Пошук")][MaxLength(256)] string? Search = null,
    CounterpartyKind? Kind = null,
    bool? IsActive = null);
