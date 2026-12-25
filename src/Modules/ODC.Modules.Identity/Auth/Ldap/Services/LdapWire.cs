using System.Formats.Asn1;
using System.Text;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// The few messages of LDAPv3 the cabinet needs, in their encoding (RFC 4511): the simple bind, one search, StartTLS and the
/// goodbye. Written here instead of a library over the system's <c>libldap</c>: that one takes its rules of TLS from files and
/// variables of the machine, which may turn the check of the certificate off, and gives the application no say.
/// </summary>
internal static class LdapWire
{
    /// <summary>The number of an answer to a bind.</summary>
    public const int BindResponse = 1;

    /// <summary>The number of a found entry.</summary>
    public const int SearchEntry = 4;

    /// <summary>The number of the end of a search.</summary>
    public const int SearchDone = 5;

    /// <summary>The number of a reference to another server, which the cabinet never follows.</summary>
    public const int SearchReference = 19;

    /// <summary>The number of an answer to an extended request (StartTLS).</summary>
    public const int ExtendedResponse = 24;

    /// <summary>
    /// The most entries asked for: a second one is enough to refuse.
    /// </summary>
    public const int MaxEntries = 2;

    /// <summary>
    /// The name of the StartTLS operation (RFC 4511 §4.14.1).
    /// </summary>
    private const string StartTlsName = "1.3.6.1.4.1.1466.20037";

    /// <summary>
    /// Where to search.
    /// </summary>
    private enum Scope
    {
        /// <summary>The entry itself.</summary>
        BaseObject = 0,

        /// <summary>The entry and everything below it.</summary>
        WholeSubtree = 2,
    }

    /// <summary>
    /// What to do with aliases.
    /// </summary>
    private enum Aliases
    {
        /// <summary>They are not followed.</summary>
        NeverFollow = 0,
    }

    /// <summary>
    /// Encodes a simple bind (RFC 4511 §4.2).
    /// </summary>
    /// <param name="id">The number of the message.</param>
    /// <param name="name">The name.</param>
    /// <param name="password">The password in UTF-8.</param>
    /// <returns>The message; the caller clears it.</returns>
    public static byte[] Bind(int id, string name, ReadOnlySpan<byte> password)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            using (writer.PushSequence(Application(0)))
            {
                writer.WriteInteger(3);
                WriteText(writer, name);
                writer.WriteOctetString(password, Context(0));
            }
        }

        var message = writer.Encode();

        // It clears what the writer kept of the password.
        writer.Reset();
        return message;
    }

    /// <summary>
    /// Encodes the search: the people (<c>objectClass=person</c>) with the value, two at most, with the address and the
    /// identifiers alone.
    /// </summary>
    /// <param name="id">The number of the message.</param>
    /// <param name="query">The search.</param>
    /// <param name="timeLimit">The seconds the directory may take.</param>
    /// <returns>The message.</returns>
    public static byte[] Search(int id, LdapQuery query, int timeLimit)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            using (writer.PushSequence(Application(3)))
            {
                WriteText(writer, query.BaseDn);
                writer.WriteEnumeratedValue(Scope.WholeSubtree);
                writer.WriteEnumeratedValue(Aliases.NeverFollow);
                writer.WriteInteger(MaxEntries);
                writer.WriteInteger(timeLimit);
                writer.WriteBoolean(false);
                using (writer.PushSetOf(Context(0, isConstructed: true)))
                {
                    WriteEquals(writer, "objectClass", "person"u8);
                    WriteEquals(writer, query.Attribute, query.Value.Span);
                }

                using (writer.PushSequence())
                {
                    WriteText(writer, query.MailAttribute);
                    WriteText(writer, LdapSubject.ObjectGuid);
                    WriteText(writer, LdapSubject.EntryUuid);
                    WriteText(writer, LdapSubject.NsUniqueId);
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// Encodes the request to turn TLS on.
    /// </summary>
    /// <param name="id">The number of the message.</param>
    /// <returns>The message.</returns>
    public static byte[] StartTls(int id)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            using (writer.PushSequence(Application(23)))
            {
                writer.WriteOctetString(Encoding.ASCII.GetBytes(StartTlsName), Context(0));
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// Encodes the goodbye.
    /// </summary>
    /// <param name="id">The number of the message.</param>
    /// <returns>The message.</returns>
    public static byte[] Unbind(int id)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            writer.WriteNull(new Asn1Tag(TagClass.Application, 2));
        }

        return writer.Encode();
    }

    /// <summary>
    /// Reads the envelope of an answer.
    /// </summary>
    /// <param name="message">The whole message.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="AsnContentException">It is no such message.</exception>
    public static LdapMessage Read(ReadOnlyMemory<byte> message)
    {
        var envelope = new AsnReader(message, AsnEncodingRules.BER).ReadSequence();
        if (!envelope.TryReadInt32(out var id))
        {
            throw new AsnContentException();
        }

        var tag = envelope.PeekTag();
        return tag.TagClass == TagClass.Application ? new LdapMessage(id, tag.TagValue, envelope.ReadEncodedValue()) : throw new AsnContentException();
    }

    /// <summary>
    /// Reads the result code of an answer. The directory's own text is not read: it goes nowhere.
    /// </summary>
    /// <param name="message">The answer.</param>
    /// <returns>The code (RFC 4511 §4.1.9).</returns>
    /// <exception cref="AsnContentException">It holds none.</exception>
    public static int ReadResult(LdapMessage message)
    {
        var code = Open(message).ReadEnumeratedBytes().Span;
        if (code.Length > 2)
        {
            throw new AsnContentException();
        }

        var value = 0;
        foreach (var part in code)
        {
            value = (value << 8) | part;
        }

        return value;
    }

    /// <summary>
    /// Reads a found entry.
    /// </summary>
    /// <param name="message">The answer.</param>
    /// <param name="mailAttribute">The attribute with the address.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="AsnContentException">It is no entry.</exception>
    public static LdapEntry ReadEntry(LdapMessage message, string mailAttribute)
    {
        var entry = Open(message);
        var dn = Encoding.UTF8.GetString(entry.ReadOctetString());
        var attributes = new Dictionary<string, List<byte[]>>(StringComparer.OrdinalIgnoreCase);
        var list = entry.ReadSequence();
        while (list.HasData)
        {
            var attribute = list.ReadSequence();
            var name = Encoding.UTF8.GetString(attribute.ReadOctetString());
            var values = attribute.ReadSetOf();
            var read = new List<byte[]>();
            while (values.HasData)
            {
                read.Add(values.ReadOctetString());
            }

            attributes[name] = read;
        }

        var addresses = attributes.GetValueOrDefault(mailAttribute) ?? [];
        return new LdapEntry(
            dn,
            LdapSubject.Of(name => attributes.GetValueOrDefault(name) is { Count: 1 } only ? only[0] : null),
            addresses.ConvertAll(static a => Encoding.UTF8.GetString(a)));
    }

    /// <summary>
    /// Opens the operation of an answer.
    /// </summary>
    /// <param name="message">The answer.</param>
    /// <returns>The reader of its fields.</returns>
    private static AsnReader Open(LdapMessage message)
        => new AsnReader(message.Content, AsnEncodingRules.BER).ReadSequence(Application(message.Operation));

    /// <summary>
    /// Writes an equality assertion.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="value">The value.</param>
    private static void WriteEquals(AsnWriter writer, string attribute, ReadOnlySpan<byte> value)
    {
        using (writer.PushSequence(Context(3, isConstructed: true)))
        {
            WriteText(writer, attribute);
            writer.WriteOctetString(value);
        }
    }

    /// <summary>
    /// Writes a text.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="text">The text.</param>
    private static void WriteText(AsnWriter writer, string text) => writer.WriteOctetString(Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// The tag of an operation.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The tag.</returns>
    private static Asn1Tag Application(int number) => new(TagClass.Application, number, isConstructed: true);

    /// <summary>
    /// The tag of a field.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="isConstructed">Whether it holds other fields.</param>
    /// <returns>The tag.</returns>
    private static Asn1Tag Context(int number, bool isConstructed = false) => new(TagClass.ContextSpecific, number, isConstructed);
}
