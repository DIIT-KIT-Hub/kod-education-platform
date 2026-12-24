namespace ODC.Modules.Integrations.ApiKeys.Domain;

/// <summary>
/// Why an API key ended.
/// </summary>
public enum ApiKeyEnd
{
    /// <summary>Its owner revoked it.</summary>
    Revoked,

    /// <summary>An administrator of the organization revoked it.</summary>
    RevokedByAdministrator,

    /// <summary>Its time ran out.</summary>
    Expired,

    /// <summary>The owner's account changed: a new password, a reset, a block, ended sessions.</summary>
    AccountChanged,

    /// <summary>The master database was restored from a copy: a key revoked since the copy would work again.</summary>
    Restored,
}
