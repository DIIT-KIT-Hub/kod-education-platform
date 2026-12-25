using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.UpdateAppealTopic;

/// <summary>
/// Changes a topic of appeals.
/// </summary>
/// <param name="Id">The topic.</param>
/// <param name="Name">The name.</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether registrars are offered it.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record UpdateAppealTopicCommand(Guid Id, string Name, int SortOrder, bool IsActive) : ICommand<Result>;
