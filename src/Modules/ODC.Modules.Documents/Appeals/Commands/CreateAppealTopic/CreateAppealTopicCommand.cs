using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.CreateAppealTopic;

/// <summary>
/// Adds a topic of appeals.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="SortOrder">The place in lists.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record CreateAppealTopicCommand(string Name, int SortOrder) : ICommand<Result<Guid>>;
