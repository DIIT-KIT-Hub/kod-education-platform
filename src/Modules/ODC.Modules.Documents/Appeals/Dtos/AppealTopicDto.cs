namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// A topic of the organization's list.
/// </summary>
/// <param name="Id">The topic.</param>
/// <param name="Name">Its name.</param>
/// <param name="SortOrder">Its place in lists.</param>
/// <param name="IsActive">Whether registrars are offered it.</param>
public sealed record AppealTopicDto(Guid Id, string Name, int SortOrder, bool IsActive);
