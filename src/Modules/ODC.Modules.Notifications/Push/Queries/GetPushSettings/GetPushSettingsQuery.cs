using ODC.Modules.Notifications.Push.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Push.Queries.GetPushSettings;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own browsers.")]
public sealed record GetPushSettingsQuery : IQuery<Result<PushSettingsDto>>;
