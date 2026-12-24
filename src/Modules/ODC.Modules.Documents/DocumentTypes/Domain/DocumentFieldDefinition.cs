namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// A field a document type adds to its documents. The order of the definitions is the order of the fields.
/// </summary>
/// <param name="Key">The stable key of the values (lower-case latin letters, digits and underscores), unique in the type.</param>
/// <param name="Label">The name people see.</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="IsRequired">Whether every document of the type must fill it in.</param>
/// <param name="MaxLength">The most characters of a text (<see langword="null"/>: the most its kind allows).</param>
/// <param name="Options">The options of a choice, else none.</param>
public sealed record DocumentFieldDefinition(
    string Key,
    string Label,
    DocumentFieldKind Kind,
    bool IsRequired,
    int? MaxLength,
    IReadOnlyList<string> Options)
{
    /// <summary>
    /// Whether two definitions are the same, option by option.
    /// </summary>
    /// <param name="other">The other definition.</param>
    /// <returns><see langword="true"/> when nothing differs.</returns>
    public bool Equals(DocumentFieldDefinition? other)
        => other is not null
            && Key == other.Key
            && Label == other.Label
            && Kind == other.Kind
            && IsRequired == other.IsRequired
            && MaxLength == other.MaxLength
            && Options.SequenceEqual(other.Options, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Key, Label, Kind, IsRequired, MaxLength, Options.Count);

    /// <summary>
    /// The definition as the audit trail writes it.
    /// </summary>
    /// <returns>The key, the label and the rules.</returns>
    public override string ToString()
    {
        var rules = IsRequired ? $"{Kind}, required" : $"{Kind}";
        if (MaxLength is { } length)
        {
            rules += $", max {length}";
        }

        if (Options.Count > 0)
        {
            rules += $": {string.Join(" | ", Options)}";
        }

        return $"{Key} «{Label}» ({rules})";
    }
}
