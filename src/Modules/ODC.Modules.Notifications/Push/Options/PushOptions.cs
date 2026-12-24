using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Notifications.Push.Options;

/// <summary>
/// The notifications of the browsers (section <c>Notifications:Push</c>). Without <see cref="Subject"/> nobody is offered them.
/// </summary>
public sealed class PushOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Notifications:Push";

    /// <summary>
    /// The push services of the browsers people use: Chrome, Edge and other browsers on Chromium, Firefox, Safari.
    /// </summary>
    private static readonly string[] KnownHosts =
    [
        "fcm.googleapis.com",
        "updates.push.services.mozilla.com",
        "web.push.apple.com",
        "*.push.apple.com",
        "*.notify.windows.com",
    ];

    /// <summary>
    /// Gets or sets how the operators of the push services reach whoever runs the cabinet (RFC 8292): <c>mailto:</c> with an
    /// address or an https page. They see it with every message.
    /// </summary>
    [MaxLength(200)]
    public string? Subject { get; set; }

    /// <summary>
    /// Gets the hosts a browser's subscription may name, <c>*.</c> for every host under one (none: the known push services).
    /// </summary>
    public IList<string> AllowedHosts { get; } = [];

    /// <summary>
    /// Gets a value indicating whether the notifications of the browsers are configured.
    /// </summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(Subject);

    /// <summary>
    /// Lists the hosts a subscription may name.
    /// </summary>
    /// <returns>The hosts.</returns>
    public IReadOnlyCollection<string> ListHosts() => AllowedHosts.Count > 0 ? [.. AllowedHosts] : KnownHosts;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (IsEnabled && !IsContact(Subject!))
        {
            yield return new ValidationResult("Notifications:Push:Subject is a mailto: address or an https page.", [nameof(Subject)]);
        }

        if (AllowedHosts.Any(static host => !IsHost(host)))
        {
            yield return new ValidationResult("Notifications:Push:AllowedHosts are DNS names with a dot, *. before one for every host under it.", [nameof(AllowedHosts)]);
        }
    }

    /// <summary>
    /// Whether a text is a contact as RFC 8292 wants it.
    /// </summary>
    /// <param name="subject">The text.</param>
    /// <returns>The result.</returns>
    private static bool IsContact(string subject)
        => Uri.TryCreate(subject, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeMailto && subject.Contains('@', StringComparison.Ordinal)));

    /// <summary>
    /// Whether a text is a host of the list.
    /// </summary>
    /// <param name="host">The text.</param>
    /// <returns>The result.</returns>
    private static bool IsHost(string? host)
    {
        var name = host is not null && host.StartsWith("*.", StringComparison.Ordinal) ? host[2..] : host;
        return name is not null && name.Contains('.', StringComparison.Ordinal) && Uri.CheckHostName(name) == UriHostNameType.Dns;
    }
}
