namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// The one search the cabinet makes: the people under an entry whose attribute equals a value. The value goes to the directory
/// as the bytes of an equality assertion (RFC 4511 §4.5.1.7), never as the text of a filter, so nothing in it can change the
/// filter and there is nothing to escape.
/// </summary>
/// <param name="BaseDn">The entry to look under.</param>
/// <param name="Attribute">The attribute: a constant of the code.</param>
/// <param name="Value">The value.</param>
/// <param name="MailAttribute">The attribute to read the address from: a constant of the code.</param>
internal sealed record LdapQuery(string BaseDn, string Attribute, ReadOnlyMemory<byte> Value, string MailAttribute);
