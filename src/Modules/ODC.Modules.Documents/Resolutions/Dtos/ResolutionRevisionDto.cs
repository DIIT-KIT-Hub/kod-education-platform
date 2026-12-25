using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// Body of a change that says nothing but which state of the resolution it is about.
/// </summary>
/// <param name="Revision">The revision of the resolution that was shown.</param>
public sealed record ResolutionRevisionDto([Display(Name = "Версія доручення")][Required] int? Revision);
