namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The step of a route a person decides: their own, or that of an absent participant they stand in for.
/// </summary>
/// <param name="ActedFor">The absent participant, or <see langword="null"/> for one's own step.</param>
/// <param name="OnBehalf">What the trail says of it («Петренко П. П. за: Іваненко І. І. (заміщення)»), or
/// <see langword="null"/>.</param>
internal sealed record ActingStep(Guid? ActedFor, string? OnBehalf)
{
    /// <summary>
    /// A person's own step.
    /// </summary>
    public static readonly ActingStep Own = new(null, null);

    /// <summary>
    /// Adds to the details of an audit entry in whose place the decision was made.
    /// </summary>
    /// <param name="details">The details.</param>
    /// <returns>The details with the substitution, if there is one.</returns>
    public string Describe(string details) => OnBehalf is null ? details : $"{details}; {OnBehalf}";
}
