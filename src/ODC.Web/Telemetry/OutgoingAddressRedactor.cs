using System.Diagnostics;
using OpenTelemetry;

namespace ODC.Web.Telemetry;

/// <summary>
/// Leaves of the address of an outgoing HTTP call only the server it went to, before anything exports its span. The path
/// may be a secret: the check of a new password against known breaches asks for the beginning of its hash
/// (<c>…/range/21BD1</c>), and the spans above name the person who set it (review R4-C05); a question about a certificate's
/// status names the certificate. The rule holds for every call, so a new one needs no thought.
/// </summary>
internal sealed class OutgoingAddressRedactor : BaseProcessor<Activity>
{
    /// <summary>
    /// The tags that hold the whole address: the current semantic conventions and the earlier ones.
    /// </summary>
    private static readonly string[] AddressTags = ["url.full", "http.url"];

    /// <summary>
    /// The tags that hold the part of an address after the server, in the earlier conventions and the current ones. The
    /// requests the cabinet serves keep theirs: only the spans of a client are changed.
    /// </summary>
    private static readonly string[] PathTags = ["url.path", "url.query", "http.target"];

    /// <inheritdoc />
    public override void OnEnd(Activity data)
    {
        if (data is not { Kind: ActivityKind.Client })
        {
            return;
        }

        foreach (var tag in AddressTags)
        {
            if (data.GetTagItem(tag) is { } address)
            {
                data.SetTag(tag, ServerOf(address.ToString()));
            }
        }

        foreach (var tag in PathTags)
        {
            data.SetTag(tag, null);
        }
    }

    /// <summary>
    /// The scheme, the host and the port of an address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The server, or <see langword="null"/> when the text is no address (the tag goes then).</returns>
    internal static string? ServerOf(string? address)
        => Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Host.Length > 0
            ? uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped) + "/"
            : null;
}
