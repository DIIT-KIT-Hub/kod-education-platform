namespace ODC.Modules.Documents.Registration.Dtos;

/// <summary>
/// An earlier registration of the same document of a correspondent.
/// </summary>
/// <param name="Index">Its index.</param>
/// <param name="RegisteredOn">Its day.</param>
/// <param name="DocumentId">The document, only for whoever sees it.</param>
public sealed record DuplicateRegistrationDto(string Index, DateOnly RegisteredOn, Guid? DocumentId);
