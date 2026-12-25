namespace ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;

/// <summary>
/// What an installation did.
/// </summary>
/// <param name="Types">The types it created.</param>
/// <param name="RouteName">The base route it created, or <see langword="null"/>.</param>
/// <param name="Skipped">The chosen types it left out, since the organization got them or their names meanwhile.</param>
public sealed record DocumentPackInstallationDto(IReadOnlyList<CreatedPackTypeDto> Types, string? RouteName, IReadOnlyList<string> Skipped);
