using System.Text;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// The identifier a directory gives an entry once and for ever, as it is kept in the links of the accounts:
/// <c>objectGUID</c> of Active Directory, <c>entryUUID</c> (RFC 4530) or <c>nsUniqueId</c> of the others, with the name of the
/// attribute in front. An address or a DN is none: both go to other people.
/// </summary>
internal static class LdapSubject
{
    /// <summary>The identifier of Active Directory, 16 bytes.</summary>
    public const string ObjectGuid = "objectGUID";

    /// <summary>The identifier of RFC 4530, a text.</summary>
    public const string EntryUuid = "entryUUID";

    /// <summary>The identifier of 389 Directory Server, a text.</summary>
    public const string NsUniqueId = "nsUniqueId";

    /// <summary>
    /// The longest text of an identifier.
    /// </summary>
    private const int MaxLength = 64;

    /// <summary>
    /// The attributes whose value is a text.
    /// </summary>
    private static readonly string[] Texts = [EntryUuid, NsUniqueId];

    /// <summary>
    /// Makes the identifier of an entry.
    /// </summary>
    /// <param name="attribute">Gives the only value of an attribute, or <see langword="null"/>.</param>
    /// <returns>The identifier, or <see langword="null"/>.</returns>
    public static string? Of(Func<string, byte[]?> attribute)
    {
        if (attribute(ObjectGuid) is { Length: 16 } guid)
        {
            return $"{ObjectGuid}:{Convert.ToHexStringLower(guid)}";
        }

        foreach (var name in Texts)
        {
            if (attribute(name) is { Length: > 0 and <= MaxLength } value && Array.TrueForAll(value, static b => b == '-' || char.IsAsciiLetterOrDigit((char)b)))
            {
                return $"{name}:{Encoding.ASCII.GetString(value).ToLowerInvariant()}";
            }
        }

        return null;
    }

    /// <summary>
    /// Reads an identifier back into the attribute and the value to search by.
    /// </summary>
    /// <param name="subject">The identifier.</param>
    /// <returns>The attribute and its value, or <see langword="null"/> when it is no such identifier.</returns>
    public static (string Attribute, byte[] Value)? Parse(string subject)
    {
        var parts = subject.Split(':', 2);
        if (parts.Length != 2)
        {
            return null;
        }

        return parts[0] switch
        {
            ObjectGuid when parts[1].Length == 32 && parts[1].All(char.IsAsciiHexDigit) => (ObjectGuid, Convert.FromHexString(parts[1])),
            EntryUuid => (EntryUuid, Encoding.ASCII.GetBytes(parts[1])),
            NsUniqueId => (NsUniqueId, Encoding.ASCII.GetBytes(parts[1])),
            _ => null,
        };
    }
}
