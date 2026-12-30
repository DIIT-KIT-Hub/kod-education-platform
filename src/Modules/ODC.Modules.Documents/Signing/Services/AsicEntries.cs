using System.Text;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What an ASiC container of the cabinet may hold beside the signed files (ETSI EN 319 162-1; audit SIG-07): the media type, the
/// signatures and their manifests under the names the signing library writes, and nothing else. Every name is told
/// by its exact letters: a file called <c>meta-inf/signature.p7s</c> or <c>META-INF/note.txt</c>, which one program shows and
/// another skips, would be signed by nobody while the container says it is.
/// </summary>
internal static partial class AsicEntries
{
    /// <summary>
    /// The manifest of the package (<see cref="Services.PackageManifest"/>).
    /// </summary>
    public const string PackageManifest = Folder + "manifest.xml";

    /// <summary>
    /// The entry of the media type.
    /// </summary>
    private const string MediaType = "mimetype";

    /// <summary>
    /// The folder of the metadata.
    /// </summary>
    private const string Folder = "META-INF/";

    /// <summary>
    /// How long matching a name may take.
    /// </summary>
    private const int MatchTimeout = 1000;

    /// <summary>
    /// Whether an entry is the container's metadata.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsMeta(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name == MediaType || name.StartsWith(Folder, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether an entry holds CAdES signatures.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsCadesSignature(string name) => CadesSignature().IsMatch(name);

    /// <summary>
    /// Whether an entry holds XAdES signatures.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsXadesSignatures(string name) => XadesSignatures().IsMatch(name);

    /// <summary>
    /// Whether an entry is the manifest of a CAdES signature.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsManifest(string name) => Manifest().IsMatch(name);

    /// <summary>
    /// Whether every entry of a container is one it may hold, and its media type, when it names one, is that of the format.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="format">The format (ASiC-S or ASiC-E).</param>
    /// <returns>Whether they are.</returns>
    public static bool AreSound(IReadOnlyDictionary<string, byte[]> entries, SignatureFormat format)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var type = ContainerTypeOf(format);
        return entries.All(e => IsMeta(e.Key)
            ? e.Key == MediaType
                ? Encoding.UTF8.GetString(e.Value) == type
                : IsKnown(e.Key, format)
            : IsDataName(e.Key));
    }

    /// <summary>
    /// The media type of a container.
    /// </summary>
    /// <param name="format">Its format.</param>
    /// <returns>The type.</returns>
    public static string ContainerTypeOf(SignatureFormat format)
        => format == SignatureFormat.AsicS ? "application/vnd.etsi.asic-s+zip" : "application/vnd.etsi.asic-e+zip";

    /// <summary>
    /// Whether an entry of the metadata folder is one of the format's.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="format">The format.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsKnown(string name, SignatureFormat format)
        => IsCadesSignature(name) || IsXadesSignatures(name) || (format == SignatureFormat.AsicE && (IsManifest(name) || name == PackageManifest));

    /// <summary>
    /// Whether a name may be a signed file's: it takes no name of the metadata in other letters and leads nowhere outside the folder
    /// the container is unpacked into.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>Whether it may.</returns>
    private static bool IsDataName(string name)
        => name.Length > 0
            && !name.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(name, MediaType, StringComparison.OrdinalIgnoreCase)
            && !name.Contains('\\', StringComparison.Ordinal)
            && !name.Any(char.IsControl)
            && !DriveName().IsMatch(name)
            && !Array.Exists(name.Split('/'), static part => part is "" or "." or "..");

    /// <summary>
    /// The names of CAdES signatures.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\AMETA-INF/signature[0-9]*\.p7s\z", RegexOptions.CultureInvariant, MatchTimeout)]
    private static partial Regex CadesSignature();

    /// <summary>
    /// The names of XAdES signatures files.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\AMETA-INF/signatures[0-9]*\.xml\z", RegexOptions.CultureInvariant, MatchTimeout)]
    private static partial Regex XadesSignatures();

    /// <summary>
    /// The names of manifests.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\AMETA-INF/ASiCManifest[0-9]*\.xml\z", RegexOptions.CultureInvariant, MatchTimeout)]
    private static partial Regex Manifest();

    /// <summary>
    /// A name that begins with a drive of Windows.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\A[A-Za-z]:", RegexOptions.CultureInvariant, MatchTimeout)]
    private static partial Regex DriveName();
}
