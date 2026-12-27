namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Another appeal the user reads.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Index">Its registration index.</param>
public sealed record AppealRefDto(Guid Id, string Index);
