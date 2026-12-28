namespace ODC.Modules.Integrations.Webhooks.Domain;

/// <summary>
/// Why an attempt of a delivery failed. A reason, never the text of the other server or of an exception.
/// </summary>
public enum WebhookFailure
{
    /// <summary>The server answered with a status other than 2xx.</summary>
    Status,

    /// <summary>The other system was reached and gave no whole answer in time.</summary>
    Timeout,

    /// <summary>The connection failed or was not ready in time: the name, the network or TLS.</summary>
    Connection,

    /// <summary>The address is not one the cabinet may connect to.</summary>
    AddressRefused,

    /// <summary>The signing secret cannot be read any more: it needs a new one.</summary>
    SecretUnreadable,
}
