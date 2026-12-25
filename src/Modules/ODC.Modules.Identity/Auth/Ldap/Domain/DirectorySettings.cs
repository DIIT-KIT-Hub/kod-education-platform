namespace ODC.Modules.Identity.Auth.Ldap.Domain;

/// <summary>
/// What a directory has and an OpenID Connect provider does not.
/// </summary>
/// <param name="BaseDn">The entry under which the people are looked for.</param>
/// <param name="MailAttribute">The attribute with the e-mail address.</param>
public sealed record DirectorySettings(string? BaseDn, DirectoryMailAttribute MailAttribute)
{
    /// <summary>The longest base DN.</summary>
    public const int BaseDnMaxLength = 512;
}
