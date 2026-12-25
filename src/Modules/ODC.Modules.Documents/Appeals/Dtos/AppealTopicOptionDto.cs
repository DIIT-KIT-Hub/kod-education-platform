namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// The topic of an appeal.
/// </summary>
/// <param name="Id">The topic.</param>
/// <param name="Name">Its name.</param>
public sealed record AppealTopicOptionDto(Guid Id, string Name);
