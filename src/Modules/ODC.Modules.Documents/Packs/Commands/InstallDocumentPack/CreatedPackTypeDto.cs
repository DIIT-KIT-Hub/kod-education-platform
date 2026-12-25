namespace ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;

/// <summary>
/// A type an installation created.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Name">Its name.</param>
public sealed record CreatedPackTypeDto(Guid Id, string Name);
