using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;

/// <summary>
/// How a person executes the resolutions under control they answer for.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Position">Their position now.</param>
/// <param name="Active">How many wait for their report.</param>
/// <param name="Overdue">How many of them are overdue.</param>
/// <param name="InTime">How many they executed in time in the period.</param>
/// <param name="Late">How many they executed late in the period.</param>
/// <param name="NotExecuted">How many had their last day in the period and still wait for their report.</param>
public sealed record ControlBoardPersonDto(UserRefDto Person, string? Position, int Active, int Overdue, int InTime, int Late, int NotExecuted);
