namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// When a provider is asked for its metadata again.
/// </summary>
internal enum SsoReading
{
    /// <summary>When those known are a day old.</summary>
    WhenOld = 0,

    /// <summary>A token names a key they do not hold.</summary>
    UnknownKey = 1,

    /// <summary>An administrator sets the provider up.</summary>
    Now = 2,
}
