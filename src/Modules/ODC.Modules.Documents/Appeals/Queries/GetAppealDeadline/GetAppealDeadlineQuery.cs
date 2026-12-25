using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealDeadline;

/// <summary>
/// Works out by when an appeal registered today would be answered.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="ReceivedOn">The Kyiv day it was received.</param>
/// <param name="ReceivedTime">The Kyiv time of an urgent request.</param>
/// <param name="IsSimple">Whether it needs no additional study.</param>
/// <param name="IsUrgent">Whether a request is urgent.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record GetAppealDeadlineQuery(AppealKind Kind, DateOnly ReceivedOn, TimeOnly? ReceivedTime, bool IsSimple, bool IsUrgent) : IQuery<Result<AppealDeadlineDto>>;
