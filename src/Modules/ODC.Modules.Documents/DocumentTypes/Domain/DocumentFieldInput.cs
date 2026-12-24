namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// A value the author gave to a field, not checked yet (<see cref="DocumentFields.Read(IReadOnlyList{DocumentFieldDefinition}, IReadOnlyList{DocumentFieldInput})"/>).
/// </summary>
/// <param name="Key">The key of the field.</param>
/// <param name="Value">The value as it was sent.</param>
public sealed record DocumentFieldInput(string Key, string? Value);
