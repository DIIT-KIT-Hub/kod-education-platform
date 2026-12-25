namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What a list of documents is asked for by another module.
/// </summary>
/// <param name="Scope">Which documents (a name of <c>IDocumentReader.Scopes</c>); everything the reader sees without one.</param>
/// <param name="Status">The life-cycle state (a name of <c>IDocumentReader.Statuses</c>).</param>
/// <param name="TypeId">The type.</param>
/// <param name="Search">A part of the title or the number.</param>
/// <param name="CreatedFrom">The first day of registration.</param>
/// <param name="CreatedTo">The last day of registration.</param>
/// <param name="Page">The page, from 1.</param>
/// <param name="PageSize">The rows of a page.</param>
public sealed record DocumentFilterDto(
    string? Scope,
    string? Status,
    Guid? TypeId,
    string? Search,
    DateOnly? CreatedFrom,
    DateOnly? CreatedTo,
    int Page,
    int PageSize);
