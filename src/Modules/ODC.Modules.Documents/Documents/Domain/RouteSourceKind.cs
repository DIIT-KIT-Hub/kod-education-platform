namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Whom a step of a route is addressed to.
/// </summary>
public enum RouteSourceKind
{
    /// <summary>A person the author chose.</summary>
    Person = 0,

    /// <summary>Whoever holds a role in a unit when the step is reached.</summary>
    Position = 1,

    /// <summary>Any one member of a group of signers.</summary>
    Group = 2,
}
