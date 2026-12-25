using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// A line of the timeline of an appeal.
/// </summary>
/// <param name="Id">The line.</param>
/// <param name="Kind">What was done.</param>
/// <param name="Actor">Who did it; nobody for what the cabinet did by itself.</param>
/// <param name="At">When.</param>
/// <param name="Note">What was written about it, when the user may read it.</param>
/// <param name="Day">The day it is about.</param>
public sealed record AppealActionDto(Guid Id, AppealActionKind Kind, UserRefDto? Actor, DateTimeOffset At, string? Note, DateOnly? Day);
