using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Registration.Dtos;

/// <summary>
/// The page and the filters of a book. The newest line comes first unless <c>descending</c> is <c>false</c>.
/// </summary>
public sealed record JournalFilterDto : PageRequest
{
    /// <summary>
    /// Gets the first day of registration.
    /// </summary>
    public DateOnly? From { get; init; }

    /// <summary>
    /// Gets the last day of registration (inclusive).
    /// </summary>
    public DateOnly? To { get; init; }

    /// <summary>
    /// Gets a part of the correspondent's name.
    /// </summary>
    [Display(Name = "Кореспондент")]
    [MaxLength(DocumentRegistration.CorrespondentNameMaxLength)]
    public string? Correspondent { get; init; }
}
