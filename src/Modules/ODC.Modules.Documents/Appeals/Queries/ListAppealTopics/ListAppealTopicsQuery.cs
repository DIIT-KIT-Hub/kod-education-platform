using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.ListAppealTopics;

/// <summary>
/// Lists the topics of appeals, those no longer offered too.
/// </summary>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record ListAppealTopicsQuery : IQuery<Result<IReadOnlyList<AppealTopicDto>>>;
