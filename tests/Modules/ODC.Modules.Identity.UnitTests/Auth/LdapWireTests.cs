using System.Formats.Asn1;
using System.Text;
using ODC.Modules.Identity.Auth.Ldap.Services;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// What goes to a directory: a typed address is the value of one comparison and nothing else, whatever it holds. There is no
/// text of a filter to break out of, so nothing is escaped either.
/// </summary>
public sealed class LdapWireTests
{
    [Theory]
    [InlineData("person@company.example")]
    [InlineData("*")]
    [InlineData("*)(objectClass=*")]
    [InlineData("a)(|(mail=*))@company.example")]
    [InlineData("a\\2a@company.example")]
    [InlineData("a\0b@company.example")]
    [InlineData("особа@company.example")]
    public void An_address_is_compared_whole_and_never_becomes_a_filter(string address)
    {
        var value = Encoding.UTF8.GetBytes(address);

        var message = LdapWire.Read(LdapWire.Search(7, new LdapQuery("DC=company,DC=example", "mail", value, "mail"), 5));

        Assert.Equal(7, message.Id);
        var search = new AsnReader(message.Content, AsnEncodingRules.BER).ReadSequence(new Asn1Tag(TagClass.Application, 3, isConstructed: true));
        Assert.Equal("DC=company,DC=example", Encoding.UTF8.GetString(search.ReadOctetString()));

        // The scope, no aliases, two entries at most, the time limit, values too.
        for (var i = 0; i < 5; i++)
        {
            _ = search.ReadEncodedValue();
        }

        var both = search.ReadSetOf(skipSortOrderValidation: true, new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true));
        var read = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        while (both.HasData)
        {
            // Tag 3 is a comparison for equality: neither a substring nor a presence.
            var equals = both.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 3, isConstructed: true));
            read[Encoding.UTF8.GetString(equals.ReadOctetString())] = equals.ReadOctetString();
            equals.ThrowIfNotEmpty();
        }

        Assert.Equal(["mail", "objectClass"], read.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(value, read["mail"]);
        Assert.Equal("person"u8.ToArray(), read["objectClass"]);
    }

    [Fact]
    public void An_identifier_is_read_back_and_anything_else_is_none()
    {
        var id = Guid.NewGuid().ToByteArray();
        var subject = LdapSubject.Of(name => name == LdapSubject.ObjectGuid ? id : null);
        Assert.NotNull(subject);
        var parsed = Assert.NotNull(LdapSubject.Parse(subject));
        Assert.Equal(LdapSubject.ObjectGuid, parsed.Attribute);
        Assert.Equal(id, parsed.Value);

        Assert.Equal("entryUUID:ab-1", LdapSubject.Of(static name => name == LdapSubject.EntryUuid ? "AB-1"u8.ToArray() : null));
        Assert.Null(LdapSubject.Of(static name => name == LdapSubject.EntryUuid ? "a*b"u8.ToArray() : null));
        Assert.Null(LdapSubject.Of(static _ => null));
        Assert.Null(LdapSubject.Parse("mail:person@company.example"));
        Assert.Null(LdapSubject.Parse("objectGUID:zz"));
    }
}
