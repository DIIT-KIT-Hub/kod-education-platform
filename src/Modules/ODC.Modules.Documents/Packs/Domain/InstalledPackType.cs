namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// A type an installation created.
/// </summary>
/// <param name="Code">Its code in the pack.</param>
/// <param name="Id">The type; the organization may have deleted it since.</param>
public sealed record InstalledPackType(string Code, Guid Id);
