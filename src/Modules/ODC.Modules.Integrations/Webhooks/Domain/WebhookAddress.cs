using System.Net;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.Webhooks.Domain;

/// <summary>
/// The rules of a webhook's address: HTTPS to a public DNS name at an allowed port, with nothing in it that hides where it
/// leads. Whether the name resolves to a public address is checked at every connection.
/// </summary>
public static class WebhookAddress
{
    /// <summary>The longest address.</summary>
    public const int MaxLength = 500;

    /// <summary>
    /// The endings of names that live only inside a network.
    /// </summary>
    private static readonly string[] PrivateEndings = [".local", ".localhost", ".internal", ".intranet", ".lan", ".home", ".corp", ".home.arpa"];

    /// <summary>
    /// Reads an address a person typed.
    /// </summary>
    /// <param name="value">The address.</param>
    /// <param name="allowedPorts">The ports the cabinet connects to.</param>
    /// <returns>The address as it is kept.</returns>
    /// <exception cref="DomainException">The address breaks a rule.</exception>
    public static string Normalize(string? value, IReadOnlyCollection<int> allowedPorts)
    {
        var text = Guard.Text(value, MaxLength, "Адреса вебхука");
        if (Find(text, allowedPorts) is not { } uri)
        {
            throw new DomainException(Texts.T(
                "Вкажіть адресу, що починається з https:// і містить доменне ім'я, доступне з інтернету. IP-адреси, внутрішні імена та порти, крім {0}, не підтримуються.",
                string.Join(", ", allowedPorts)));
        }

        return Guard.Text(uri.AbsoluteUri, MaxLength, "Адреса вебхука");
    }

    /// <summary>
    /// Reads an address when it keeps to the rules.
    /// </summary>
    /// <param name="value">The address.</param>
    /// <param name="allowedPorts">The ports the cabinet connects to.</param>
    /// <returns>The address, or <see langword="null"/>.</returns>
    public static Uri? Find(string value, IReadOnlyCollection<int> allowedPorts)
    {
        ArgumentNullException.ThrowIfNull(allowedPorts);
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.UserInfo.Length == 0
            && uri.Fragment.Length == 0
            && allowedPorts.Contains(uri.Port)
            && IsPublicName(uri)
                ? uri
                : null;
    }

    /// <summary>
    /// Whether the host is a DNS name of the Internet, by its form.
    /// </summary>
    /// <param name="uri">The address.</param>
    /// <returns>The result.</returns>
    private static bool IsPublicName(Uri uri)
    {
        var host = uri.IdnHost.TrimEnd('.');
        return uri.HostNameType == UriHostNameType.Dns
            && !IPAddress.TryParse(host, out _)
            && host.Contains('.', StringComparison.Ordinal)
            && !Array.Exists(PrivateEndings, ending => host.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
    }
}
