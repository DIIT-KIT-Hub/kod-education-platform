using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// A saved signing route.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether every author of the organization uses it.</param>
/// <param name="SigningMode">The signing order.</param>
/// <param name="Signature">The signature every signer makes, or null when each document takes the one of its file.</param>
/// <param name="Signers">The people in signing order.</param>
/// <param name="CanEdit">Whether the user may change, share and delete it.</param>
public sealed record SavedRouteDto(
    Guid Id,
    string Name,
    bool IsShared,
    SigningMode SigningMode,
    SignatureProfileDto? Signature,
    IReadOnlyList<SavedRouteSignerDto> Signers,
    bool CanEdit);
