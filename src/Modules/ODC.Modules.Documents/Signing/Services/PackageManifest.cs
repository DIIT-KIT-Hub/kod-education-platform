using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The manifest of the package in an ASiC-E container (<c>META-INF/manifest.xml</c>, OpenDocument part 3), which the provider's
/// library writes beside a XAdES signature: the media type of the container and of its files. No signature covers it, so it
/// may hold nothing but that (review R3-C02).
/// </summary>
internal static partial class PackageManifest
{
    /// <summary>
    /// How long matching a media type may take.
    /// </summary>
    private const int MatchTimeout = 1000;

    /// <summary>
    /// The path of the container itself.
    /// </summary>
    private const string Root = "/";

    /// <summary>
    /// The media type of the container.
    /// </summary>
    private const string ContainerType = "application/vnd.etsi.asic-e+zip";

    /// <summary>
    /// The namespace of its elements and attributes.
    /// </summary>
    private static readonly XNamespace Space = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    /// <summary>
    /// Whether a manifest gives the media types of the container and of files it holds, each once, and nothing else: no text,
    /// comment, instruction, other element or attribute.
    /// </summary>
    /// <param name="xml">The manifest.</param>
    /// <param name="data">The names of the signed files.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="XadesLimitException">The manifest goes beyond a limit.</exception>
    public static bool IsSound(byte[] xml, IReadOnlyCollection<string> data, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(budget);
        if (XadesDocument.LoadPlain(xml, budget) is not { Document: { } document } root
            || root.Name != Space + "manifest"
            || !HoldsElementsOnly(document) || !HoldsElementsOnly(root)
            || !root.Attributes().All(static a => IsDeclaration(a) || (a.Name == Space + "version" && Version().IsMatch(a.Value))))
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in root.Elements())
        {
            budget.Step();
            if (entry.Name != Space + "file-entry" || entry.HasElements || !HoldsElementsOnly(entry)
                || !entry.Attributes().All(static a => IsDeclaration(a) || a.Name == Space + "full-path" || a.Name == Space + "media-type")
                || (string?)entry.Attribute(Space + "full-path") is not { } path
                || (string?)entry.Attribute(Space + "media-type") is not { } type
                || !seen.Add(path)
                || !(path == Root ? type == ContainerType : data.Contains(path, StringComparer.Ordinal) && MediaType().IsMatch(type)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether a node holds elements and white space only.
    /// </summary>
    /// <param name="container">The node.</param>
    /// <returns>Whether it does.</returns>
    private static bool HoldsElementsOnly(XContainer container)
        => container.Nodes().All(static n => n is XElement || (n is XText text and not XCData && text.Value.All(static c => c is ' ' or '\t' or '\r' or '\n')));

    /// <summary>
    /// Whether an attribute only declares the manifest's namespace.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsDeclaration(XAttribute attribute) => attribute.IsNamespaceDeclaration && attribute.Value == Space.NamespaceName;

    /// <summary>
    /// A media type without parameters.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]{0,126}/[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]{0,126}\z", RegexOptions.CultureInvariant, MatchTimeout)]
    private static partial Regex MediaType();

    /// <summary>
    /// A version of the format.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\A[0-9]{1,2}\.[0-9]{1,2}\z", RegexOptions.CultureInvariant, MatchTimeout)]
    private static partial Regex Version();
}
