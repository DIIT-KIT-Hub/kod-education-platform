using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// A resolution to be written.
/// </summary>
/// <param name="Text">What is asked.</param>
/// <param name="DueOn">The last day, in Kyiv time.</param>
/// <param name="IsControlled">Whether its execution is watched.</param>
/// <param name="People">Who carries it out.</param>
/// <param name="WorkingDays">The last day as a number of working days from today, instead of <paramref name="DueOn"/>.</param>
public sealed record ResolutionDraft(string Text, DateOnly? DueOn, bool IsControlled, IReadOnlyList<ResolutionPerson> People, int? WorkingDays = null);
