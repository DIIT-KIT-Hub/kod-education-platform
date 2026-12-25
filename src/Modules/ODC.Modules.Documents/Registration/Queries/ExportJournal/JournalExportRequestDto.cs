using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Queries.ExportJournal;

/// <summary>
/// Body of <c>POST /api/v1/registration-journals/{id}/exports</c>: the filters never travel in an address.
/// </summary>
/// <param name="Format">The file format.</param>
/// <param name="From">The first day of registration.</param>
/// <param name="To">The last day of registration (inclusive).</param>
/// <param name="Correspondent">A part of the correspondent's name.</param>
/// <param name="Search">A part of the index, the title, the summary or the correspondent's number.</param>
public sealed record JournalExportRequestDto(
    [Display(Name = "Формат файлу")][Required] RegisterFormat? Format,
    DateOnly? From = null,
    DateOnly? To = null,
    [Display(Name = "Кореспондент")][MaxLength(DocumentRegistration.CorrespondentNameMaxLength)] string? Correspondent = null,
    [Display(Name = "Пошук")][MaxLength(256)] string? Search = null);
