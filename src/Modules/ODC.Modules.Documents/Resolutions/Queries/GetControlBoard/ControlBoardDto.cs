namespace ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;

/// <summary>
/// The resolutions under control in the units the reader watches.
/// </summary>
/// <param name="Days">The period of the executed ones, in days.</param>
/// <param name="Active">How many wait for the report of their responsible person.</param>
/// <param name="Overdue">How many of them are past their last day.</param>
/// <param name="DueSoon">How many of them end today or within three days.</param>
/// <param name="Reported">How many are reported and wait for their author.</param>
/// <param name="InTime">How many were executed in the period by their last day, or had none.</param>
/// <param name="Late">How many were executed in the period after it.</param>
/// <param name="Units">The same by the units of the responsible people.</param>
/// <param name="People">The same by the responsible people: those with the most overdue ones first, a hundred at most.</param>
/// <param name="NotExecuted">How many had their last day in the period, before today, and still wait for a report.</param>
/// <param name="TakenOff">How many times one was taken off control in the period.</param>
public sealed record ControlBoardDto(
    int Days,
    int Active,
    int Overdue,
    int DueSoon,
    int Reported,
    int InTime,
    int Late,
    IReadOnlyList<ControlBoardUnitDto> Units,
    IReadOnlyList<ControlBoardPersonDto> People,
    int NotExecuted,
    int TakenOff);
