using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;

/// <summary>
/// Extends the deadline of an appeal, once the applicant was told of it.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Extension">How it is extended.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record ExtendAppealCommand(Guid Id, AppealExtension Extension, int Revision) : ICommand<Result>;
