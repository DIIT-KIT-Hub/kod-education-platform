using ODC.Modules.Integrations.Webhooks.Domain;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// How an attempt of a delivery ended.
/// </summary>
/// <param name="StatusCode">The status, if the server answered.</param>
/// <param name="Failure">Why it failed, or <see langword="null"/> when the server took it.</param>
internal readonly record struct WebhookOutcome(int? StatusCode, WebhookFailure? Failure)
{
    /// <summary>
    /// Gets a value indicating whether the server answered that the address is gone for good.
    /// </summary>
    public bool IsGone => StatusCode == StatusCodes.Status410Gone;
}
