using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.DeleteAppealTopic;

/// <summary>
/// Deletes a topic no appeal has.
/// </summary>
/// <param name="Id">The topic.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record DeleteAppealTopicCommand(Guid Id) : ICommand<Result>;
