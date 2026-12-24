namespace ODC.Modules.Documents.Documents.Register.Dtos;

/// <summary>
/// A person the register may be filtered by.
/// </summary>
/// <param name="Id">The person.</param>
/// <param name="FullName">The full name.</param>
/// <param name="Position">The primary position, if they hold one here.</param>
/// <param name="PhotoId">The profile photo, if uploaded.</param>
public sealed record DocumentPersonDto(Guid Id, string FullName, string? Position, Guid? PhotoId);
