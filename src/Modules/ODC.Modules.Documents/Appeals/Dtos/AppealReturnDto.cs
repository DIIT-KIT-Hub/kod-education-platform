using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// The return of an appeal to its applicant: planned, or made.
/// </summary>
/// <param name="Reason">Why.</param>
/// <param name="ReturnBy">The last Kyiv day it is returned in time.</param>
/// <param name="ReturnedOn">The day it was returned; nothing while it is only planned.</param>
public sealed record AppealReturnDto(AppealReturnReason Reason, DateOnly ReturnBy, DateOnly? ReturnedOn);
