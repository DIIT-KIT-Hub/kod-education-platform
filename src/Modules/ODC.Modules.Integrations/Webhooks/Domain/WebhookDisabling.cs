namespace ODC.Modules.Integrations.Webhooks.Domain;

/// <summary>
/// Why the cabinet switched a webhook off by itself.
/// </summary>
public enum WebhookDisabling
{
    /// <summary>Too many attempts failed in a row.</summary>
    TooManyFailures,

    /// <summary>The server answered that the address is gone for good (410).</summary>
    Gone,
}
