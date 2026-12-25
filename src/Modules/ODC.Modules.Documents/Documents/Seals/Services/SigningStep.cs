using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;

namespace ODC.Modules.Documents.Documents.Seals.Services;

/// <summary>
/// A step of a route that is made with a key: a signature or a seal.
/// </summary>
/// <param name="Acting">Whose step the person takes.</param>
/// <param name="Role">What the step asks for.</param>
internal sealed record SigningStep(ActingStep Acting, ParticipantRole Role)
{
    /// <summary>
    /// Gets a value indicating whether the step asks for the seal of the organization.
    /// </summary>
    public bool IsSeal => Role == ParticipantRole.Seal;
}
