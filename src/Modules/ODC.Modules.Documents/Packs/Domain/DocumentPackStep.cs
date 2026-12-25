using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// A step of the route of a pack.
/// </summary>
/// <param name="RoleCode">The code of the predefined role the position has.</param>
/// <param name="Position">What the position is called, in Ukrainian.</param>
/// <param name="Role">What is asked of its holder.</param>
public sealed record DocumentPackStep(string RoleCode, string Position, ParticipantRole Role);
