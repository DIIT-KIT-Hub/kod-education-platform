using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A condition of a stage as it is sent: written by whoever keeps a base route, or given back unchanged with a document the route was
/// applied to.
/// </summary>
public sealed class StageConditionInputDto
{
    /// <summary>
    /// Gets or sets the key of an own field of the type, or <c>$unit</c>, <c>$type</c>, <c>$amount</c>.
    /// </summary>
    [Display(Name = "Поле умови")]
    [Required]
    [MaxLength(32)]
    public string Field { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how the field is compared.
    /// </summary>
    [Display(Name = "Порівняння")]
    [Required]
    public StageConditionOperator? Operator { get; set; }

    /// <summary>
    /// Gets or sets what it is compared with (nothing for a flag).
    /// </summary>
    [Display(Name = "Значення умови")]
    [MaxLength(StageConditions.MaxValues)]
    public List<string> Values { get; set; } = [];

    /// <summary>
    /// Reads the condition; what its field is called is found by the server.
    /// </summary>
    /// <returns>The condition.</returns>
    public StageCondition ToCondition() => new(Field.Trim(), Operator!.Value, [.. (Values ?? []).OfType<string>()], string.Empty, []);
}
