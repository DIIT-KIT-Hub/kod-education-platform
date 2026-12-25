namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// A person of a resolution and what is asked of them.
/// </summary>
/// <param name="UserId">The person.</param>
/// <param name="Part">What is asked.</param>
public readonly record struct ResolutionPerson(Guid UserId, ResolutionPart Part);
