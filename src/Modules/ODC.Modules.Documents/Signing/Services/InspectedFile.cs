namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A file a signed container signs.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Content">Its bytes.</param>
internal sealed record InspectedFile(string Name, byte[] Content);
