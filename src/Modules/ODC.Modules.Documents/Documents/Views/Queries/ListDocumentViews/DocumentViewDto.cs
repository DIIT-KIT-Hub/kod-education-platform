using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Views.Queries.ListDocumentViews;

/// <summary>
/// When a person opened a document.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Position">The primary position, if they hold one here.</param>
/// <param name="FirstViewedAt">When they opened the card first (<see langword="null"/> when only a file).</param>
/// <param name="LastViewedAt">When they opened the card last.</param>
/// <param name="ViewCount">How many times they opened the card.</param>
/// <param name="LastDownloadedAt">When they opened or downloaded a file last.</param>
/// <param name="DownloadCount">How many times they opened or downloaded a file.</param>
public sealed record DocumentViewDto(
    UserRefDto Person,
    string? Position,
    DateTimeOffset? FirstViewedAt,
    DateTimeOffset? LastViewedAt,
    int ViewCount,
    DateTimeOffset? LastDownloadedAt,
    int DownloadCount);
