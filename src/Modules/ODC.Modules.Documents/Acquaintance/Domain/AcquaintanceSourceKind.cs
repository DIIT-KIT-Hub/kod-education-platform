namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// What the recipients of a round are chosen by.
/// </summary>
public enum AcquaintanceSourceKind
{
    /// <summary>Everybody who works in a unit.</summary>
    Unit = 0,

    /// <summary>Everybody who holds a role in a unit.</summary>
    Position = 1,

    /// <summary>The people of a group of signers.</summary>
    Group = 2,

    /// <summary>One person.</summary>
    Person = 3,
}
