using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;

/// <summary>
/// Changes a webhook; switching it on again forgets the failures it was switched off for.
/// </summary>
/// <param name="Id">The webhook.</param>
/// <param name="Name">The name.</param>
/// <param name="Url">The address.</param>
/// <param name="Events">The names of the events.</param>
/// <param name="IsActive">Whether events are delivered.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Integrations.Manage)]
[RequiresStepUp]
public sealed record UpdateWebhookCommand(Guid Id, string Name, string Url, IReadOnlyList<string> Events, bool IsActive, string? Revision = null) : ICommand<Result>;
