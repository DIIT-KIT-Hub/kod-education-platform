namespace ODC.Web.Logging;

/// <summary>
/// The addresses whose last part is a secret: the public verification of a document, at the API and at the page a QR code
/// opens. The log and the traces keep the address without it — whoever reads them does not hold the printed copy.
/// </summary>
internal static class SecretPaths
{
    /// <summary>
    /// What stands in place of the secret.
    /// </summary>
    private const string Mask = "***";

    /// <summary>
    /// The beginnings of the addresses.
    /// </summary>
    private static readonly string[] Prefixes = ["/api/v1/verification/", "/verify/"];

    /// <summary>
    /// Hides the secret of an address, wherever it stands behind an organization's prefix.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The path as it may be written down.</returns>
    public static string Hide(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (var prefix in Prefixes)
        {
            var start = path.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (start >= 0)
            {
                return string.Concat(path.AsSpan(0, start + prefix.Length), Mask);
            }
        }

        return path;
    }
}
