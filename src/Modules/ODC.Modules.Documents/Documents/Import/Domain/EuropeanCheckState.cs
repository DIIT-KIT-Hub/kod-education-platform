namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// What became of the check of an imported signature by the trusted lists of the EU, which a tool outside the cabinet makes.
/// Only a signature whose issuer the Ukrainian list does not name is checked so; the others have none of these.
/// </summary>
public enum EuropeanCheckState
{
    /// <summary>It was not made: there is no service for it, or the service gave no conclusion.</summary>
    NotMade = 0,

    /// <summary>It was made; the conclusion is the tool's.</summary>
    Made = 1,
}
