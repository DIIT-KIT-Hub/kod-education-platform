namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// The deadline of an appeal.
/// </summary>
/// <param name="Day">Its Kyiv day.</param>
/// <param name="At">Its moment: the end of that day, or the very hour for an urgent request.</param>
public sealed record AppealDeadline(DateOnly Day, DateTimeOffset At);
