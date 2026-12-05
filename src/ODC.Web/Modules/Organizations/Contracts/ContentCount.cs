namespace ODC.Web.Modules.Organizations.Contracts;

/// <summary>
/// The count of one kind of an organization's content.
/// </summary>
/// <param name="Kind">The kind (<see cref="ContentKinds"/>).</param>
/// <param name="Count">How many there are.</param>
/// <param name="ByState">How many there are in each state, by the state's name, when the kind has states.</param>
public sealed record ContentCount(string Kind, int Count, IReadOnlyDictionary<string, int>? ByState = null);
