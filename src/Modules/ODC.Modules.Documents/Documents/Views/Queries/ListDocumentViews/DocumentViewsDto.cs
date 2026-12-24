using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Views.Queries.ListDocumentViews;

/// <summary>
/// Who opened a document and who has not yet.
/// </summary>
/// <param name="People">The people who opened it, the latest first (at most a hundred).</param>
/// <param name="TotalCount">How many people opened it.</param>
/// <param name="NotOpened">The people of its route it was sent to who have not opened its card.</param>
public sealed record DocumentViewsDto(IReadOnlyList<DocumentViewDto> People, int TotalCount, IReadOnlyList<UserRefDto> NotOpened);
