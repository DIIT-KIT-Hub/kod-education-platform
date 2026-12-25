using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// One term that changed.
/// </summary>
/// <param name="Field">The term.</param>
/// <param name="Before">
/// The former value: a day as <c>yyyy-MM-dd</c>, a number with a point, <c>true</c> or <c>false</c>, a name of a person or a
/// unit; none when there was no value, and always none for the notes.
/// </param>
/// <param name="After">The new value, written the same way.</param>
public sealed record ContractFieldChangeDto(ContractField Field, string? Before, string? After);
