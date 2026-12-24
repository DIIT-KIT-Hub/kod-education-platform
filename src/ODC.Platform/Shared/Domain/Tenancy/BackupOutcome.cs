namespace ODC.Platform.Shared.Domain.Tenancy;

/// <summary>
/// How far a backup got.
/// </summary>
public enum BackupOutcome
{
    /// <summary>An administrator asked for it; the background work has not begun it yet.</summary>
    Queued,

    /// <summary>It is being made or read back.</summary>
    Running,

    /// <summary>The backup stands whole under its name.</summary>
    Succeeded,

    /// <summary>It was not made, or what was made does not read.</summary>
    Failed,

    /// <summary>The server or the command stopped in the middle; nothing is known to be wrong.</summary>
    Interrupted,
}
