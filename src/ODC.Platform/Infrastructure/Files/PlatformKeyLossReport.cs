namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// What declaring the platform's key lost did (<see cref="PlatformKeyLoss.DeclareLostAsync"/>, review R5-Y01).
/// </summary>
/// <param name="FilesAside">Where the platform's folder of the private storage was moved, or null when there was none.</param>
/// <param name="ArchivesAside">Where the platform's audit archives were moved, or null when there were none.</param>
/// <param name="Archives">How many archives were moved.</param>
/// <param name="Photos">How many accounts lost their profile photo (they are asked for a new one).</param>
/// <param name="Images">How many image rows were forgotten.</param>
/// <param name="References">How many rows of modules were forgotten (the attachments of requests to the support).</param>
public sealed record PlatformKeyLossReport(string? FilesAside, string? ArchivesAside, int Archives, int Photos, int Images, int References);
