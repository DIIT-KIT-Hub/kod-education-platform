namespace ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;

/// <summary>
/// A pack as the page lists it.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Version">The version the cabinet offers.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">What it is for.</param>
/// <param name="Types">The names of its types.</param>
/// <param name="Installation">The latest installation here, or <see langword="null"/>.</param>
public sealed record DocumentPackDto(string Id, int Version, string Name, string Description, IReadOnlyList<string> Types, DocumentPackInstallationInfoDto? Installation);
