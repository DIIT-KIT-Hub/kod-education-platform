using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// The days a person is away were recorded with whoever acts for them meanwhile.
/// </summary>
/// <param name="AbsenceId">The absence.</param>
/// <param name="ActorId">Who recorded it: the person themselves or an administrator.</param>
/// <param name="MemberId">Who is away.</param>
/// <param name="SubstituteId">Who acts for them.</param>
/// <param name="StartsOn">The first day, in Kyiv time.</param>
/// <param name="EndsOn">The last day.</param>
[IntegrationEvent("documents.absence-recorded")]
public sealed record AbsenceRecorded(Guid AbsenceId, Guid ActorId, Guid MemberId, Guid SubstituteId, DateOnly StartsOn, DateOnly EndsOn) : IIntegrationEvent;
