using System.Globalization;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The names of the stored files, the same in every store: <c>orgs/{organization}/…</c> and <c>platform/…</c>. They hold
/// identifiers only.
/// </summary>
internal static class BlobNames
{
    /// <summary>
    /// What the names of the platform's files begin with.
    /// </summary>
    public const string Platform = "platform/";

    /// <summary>
    /// The end of the name of a file that is not whole or not in its place yet.
    /// </summary>
    public const string TemporarySuffix = ".tmp";

    /// <summary>
    /// The end of the name of a file's copy with a new key (<see cref="FileKeyRotation"/>).
    /// </summary>
    public const string RekeySuffix = ".rekey.tmp";

    /// <summary>
    /// What the names of an organization's files begin with, without the slash.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The beginning.</returns>
    public static string RootOf(Guid organization) => string.Create(CultureInfo.InvariantCulture, $"orgs/{organization:N}");

    /// <summary>
    /// What the names of an owner's files begin with.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform.</param>
    /// <returns>The prefix, with its slash.</returns>
    public static string PrefixOf(Guid? organization) => organization is { } id ? RootOf(id) + "/" : Platform;

    /// <summary>
    /// Whether a name is of a file not whole or not in its place yet.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The result.</returns>
    public static bool IsTemporary(string name) => name.EndsWith(TemporarySuffix, StringComparison.OrdinalIgnoreCase);
}
