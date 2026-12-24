namespace ODC.Web.Realtime;

/// <summary>
/// The Redis server the cabinet's servers pass live messages through (section <c>Realtime:Redis</c>).
/// </summary>
public sealed class RedisBackplaneOptions
{
    /// <summary>
    /// The longest channel prefix.
    /// </summary>
    public const int ChannelPrefixMaxLength = 64;

    /// <summary>
    /// Gets or sets the connection string of StackExchange.Redis (<c>redis.example.gov.ua:6380,ssl=true,password=…</c>). It
    /// is a secret (user secrets, a systemd credential) and never logged. Empty: no backplane.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the beginning of every channel's name: two cabinets on one Redis need different ones, the servers of one
    /// cabinet the same.
    /// </summary>
    public string ChannelPrefix { get; set; } = "odc";
}
