using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// The signature of a delivery: <c>v1=</c> and the HMAC-SHA256, in lower-case hexadecimal digits, of the time in Unix
/// seconds, a dot and the body, keyed with the whole text of the webhook's secret. The time inside keeps an old delivery from
/// being sent again as a new one.
/// </summary>
internal static class WebhookSignature
{
    /// <summary>
    /// Signs a body.
    /// </summary>
    /// <param name="secret">The webhook's secret.</param>
    /// <param name="timestamp">The time, Unix seconds.</param>
    /// <param name="body">The body as it is sent.</param>
    /// <returns>The value of <c>ODC-Signature</c>.</returns>
    public static string Sign(string secret, long timestamp, string body)
    {
        var signed = Encoding.UTF8.GetBytes($"{timestamp.ToString(CultureInfo.InvariantCulture)}.{body}");
        return $"v1={Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed))}";
    }
}
