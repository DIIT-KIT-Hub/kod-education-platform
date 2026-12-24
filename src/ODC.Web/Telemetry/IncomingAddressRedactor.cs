using System.Diagnostics;
using ODC.Web.Logging;
using OpenTelemetry;

namespace ODC.Web.Telemetry;

/// <summary>
/// Takes the secret part out of the address of a request the cabinet serves (<see cref="SecretPaths"/>) before anything
/// exports its span: the code of a printed copy is as good as the copy.
/// </summary>
internal sealed class IncomingAddressRedactor : BaseProcessor<Activity>
{
    /// <summary>
    /// The tags that hold the path: the current semantic conventions and the earlier ones.
    /// </summary>
    private static readonly string[] PathTags = ["url.path", "http.target", "http.url"];

    /// <inheritdoc />
    public override void OnEnd(Activity data)
    {
        if (data is { Kind: ActivityKind.Client })
        {
            return;
        }

        foreach (var tag in PathTags)
        {
            if (data.GetTagItem(tag)?.ToString() is { } path)
            {
                data.SetTag(tag, SecretPaths.Hide(path));
            }
        }
    }
}
