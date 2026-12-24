namespace ODC.Modules.Integrations.Webhooks.Dtos;

/// <summary>
/// The signing secret of a webhook: only the answers to its creation and to its replacement ever hold it.
/// </summary>
/// <param name="Id">The webhook.</param>
/// <param name="Secret">The secret.</param>
public sealed record WebhookSecretDto(Guid Id, string Secret);
