namespace ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;

/// <summary>
/// When a pack was installed.
/// </summary>
/// <param name="InstalledAt">The moment.</param>
/// <param name="InstalledBy">Who did it.</param>
/// <param name="Version">The version that was installed.</param>
public sealed record DocumentPackInstallationInfoDto(DateTimeOffset InstalledAt, string InstalledBy, int Version);
