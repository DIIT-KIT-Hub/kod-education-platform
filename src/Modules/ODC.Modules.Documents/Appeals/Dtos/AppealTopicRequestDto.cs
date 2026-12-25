using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Body of the requests that add or change a topic of appeals.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether registrars are offered it; a new one is.</param>
public sealed record AppealTopicRequestDto(
    [Display(Name = "Назва")][Required][MaxLength(AppealTopic.NameMaxLength)] string Name,
    [Display(Name = "Порядок")][Range(0, AppealTopic.MaxSortOrder)] int? SortOrder = null,
    bool? IsActive = null);
