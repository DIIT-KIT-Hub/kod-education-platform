using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.ShortenAppeal;

/// <summary>
/// Shortens the deadline of an appeal at the applicant's reasoned request.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="DueOn">The new last day.</param>
/// <param name="Reason">Why.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record ShortenAppealCommand(Guid Id, DateOnly DueOn, string Reason, int Revision) : ICommand<Result>;
