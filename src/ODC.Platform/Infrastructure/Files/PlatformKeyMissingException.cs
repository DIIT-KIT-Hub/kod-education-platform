namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The master database holds no key of the platform's files, but files, archives or rows encrypted with one exist
/// (review R5-V07): the master database was restored from a copy older than the key, or the settings name another master
/// database. A new key would make all of them unreadable, so none is created; the start stops with this explanation
/// (docs/DEPLOYMENT.md, "The platform's key").
/// </summary>
public sealed class PlatformKeyMissingException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformKeyMissingException"/> class.
    /// </summary>
    public PlatformKeyMissingException()
        : this([])
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformKeyMissingException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public PlatformKeyMissingException(string message)
        : base(message)
    {
        Traces = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformKeyMissingException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public PlatformKeyMissingException(string message, Exception innerException)
        : base(message, innerException)
    {
        Traces = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformKeyMissingException"/> class.
    /// </summary>
    /// <param name="traces">What shows the key existed.</param>
    public PlatformKeyMissingException(IReadOnlyList<string> traces)
        : base(Describe(traces))
    {
        Traces = traces;
    }

    /// <summary>
    /// Gets what shows the key existed.
    /// </summary>
    public IReadOnlyList<string> Traces { get; }

    /// <summary>
    /// The explanation for the operator.
    /// </summary>
    /// <param name="traces">What shows the key existed.</param>
    /// <returns>The message.</returns>
    private static string Describe(IReadOnlyList<string> traces)
        => $"The master database holds no key of the platform's files (table platform_secrets, name '{PlatformSecret.FileKeysName}'), "
            + $"but what was encrypted with one exists: {string.Join("; ", traces)}. A new key would make all of it unreadable, so none is created. "
            + "The master database was probably restored from a copy older than the key, or the settings name another master database: "
            + "restore the row from a backup of the master database that holds it (with the same Data Protection keys), or point the settings at the right database. "
            + "Only if that key is lost for good, run the operator command \"platform-key lost\" (it lists what would go) and then \"platform-key lost --yes\": "
            + "it moves those files and archives aside, forgets the rows that name them (profile photos, images, attachments of requests), audits it and creates a new key "
            + "(docs/DEPLOYMENT.md, \"The platform's key\"; review R5-Y01).";
}
