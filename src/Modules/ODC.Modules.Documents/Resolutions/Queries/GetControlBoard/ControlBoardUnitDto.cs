namespace ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;

/// <summary>
/// How a unit executes the resolutions under control its people answer for.
/// </summary>
/// <param name="UnitId">The unit (<see langword="null"/> for people without a position any more).</param>
/// <param name="Name">Its name.</param>
/// <param name="Active">How many wait for a report.</param>
/// <param name="Overdue">How many of them are overdue.</param>
/// <param name="InTime">How many were executed in time in the period.</param>
/// <param name="Late">How many were executed late in the period.</param>
/// <param name="NotExecuted">How many had their last day in the period and still wait for a report.</param>
public sealed record ControlBoardUnitDto(Guid? UnitId, string Name, int Active, int Overdue, int InTime, int Late, int NotExecuted);
