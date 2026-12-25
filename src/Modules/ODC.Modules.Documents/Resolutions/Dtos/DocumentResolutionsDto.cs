namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// The resolutions on a document the reader sees.
/// </summary>
/// <param name="Items">The resolutions, each one followed by those under it.</param>
/// <param name="CanCreate">Whether the reader writes a new one.</param>
public sealed record DocumentResolutionsDto(IReadOnlyList<ResolutionDto> Items, bool CanCreate);
