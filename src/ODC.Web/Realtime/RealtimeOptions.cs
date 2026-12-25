namespace ODC.Web.Realtime;

/// <summary>
/// The live messages of several processes (section <c>Realtime</c>). One process needs nothing here: it reaches its own
/// connections itself.
/// </summary>
public sealed class RealtimeOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Realtime";

    /// <summary>
    /// The key of the connection string, whose presence turns the backplane on.
    /// </summary>
    public const string RedisConnectionStringKey = $"{SectionName}:Redis:{nameof(RedisBackplaneOptions.ConnectionString)}";

    /// <summary>
    /// Gets or sets the Redis the servers pass live messages through.
    /// </summary>
    public RedisBackplaneOptions Redis { get; set; } = new();

    /// <summary>
    /// Tells whether the configuration names a backplane.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool HasBackplane(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return !string.IsNullOrWhiteSpace(configuration[RedisConnectionStringKey]);
    }
}
