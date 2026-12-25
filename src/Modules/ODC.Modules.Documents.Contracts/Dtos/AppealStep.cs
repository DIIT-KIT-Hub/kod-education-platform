namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What an <c>AppealProgressed</c> event tells of.
/// </summary>
public enum AppealStep
{
    /// <summary>The appeal was given to a person, or taken back to work.</summary>
    Assigned,

    /// <summary>Its deadline or its state changed: what was said of it before may not hold any more.</summary>
    Changed,
}
