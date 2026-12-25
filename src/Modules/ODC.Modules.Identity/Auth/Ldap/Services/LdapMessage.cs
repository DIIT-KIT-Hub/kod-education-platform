namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// An answer of a directory (RFC 4511 §4.1.1).
/// </summary>
/// <param name="Id">The request it answers.</param>
/// <param name="Operation">The number of its kind (the application tag).</param>
/// <param name="Content">The encoded operation.</param>
internal sealed record LdapMessage(int Id, int Operation, ReadOnlyMemory<byte> Content);
