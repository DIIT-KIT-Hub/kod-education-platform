using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A stage of a route as an author sends it: a form names its fields <c>Stages[0].Participants[0].UserId</c>.
/// </summary>
public sealed class RouteStageInputDto
{
    /// <summary>
    /// Gets or sets the people who act at the same time.
    /// </summary>
    [Display(Name = "Учасники етапу")]
    [Required]
    [MaxLength(Document.MaxSigners)]
    public List<RouteParticipantInputDto> Participants { get; set; } = [];

    /// <summary>
    /// Gets or sets how many calendar days they have from the moment the stage opens (no deadline when not given).
    /// </summary>
    [Display(Name = "Строк етапу, днів")]
    [Range(1, DeadlineRules.MaxDays)]
    public int? DaysLimit { get; set; }

    /// <summary>
    /// Gets or sets the conditions of the stage: all of them must be met for a document to go along it (none: it always does).
    /// </summary>
    [Display(Name = "Умови етапу")]
    [MaxLength(StageConditions.MaxPerStage)]
    public List<StageConditionInputDto> Conditions { get; set; } = [];

    /// <summary>
    /// Reads the stages of a request (their annotations have been checked; a JSON <c>null</c> among them is left out).
    /// </summary>
    /// <param name="stages">The stages as they were sent.</param>
    /// <returns>The stages.</returns>
    public static IReadOnlyList<RouteStage> Read(IEnumerable<RouteStageInputDto>? stages)
        =>
        [
            .. (stages ?? []).OfType<RouteStageInputDto>().Select(static stage => new RouteStage(
                [.. stage.Participants.OfType<RouteParticipantInputDto>().Select(static p => p.ToParticipant())],
                stage.DaysLimit,
                [.. (stage.Conditions ?? []).OfType<StageConditionInputDto>().Select(static c => c.ToCondition())])),
        ];
}
