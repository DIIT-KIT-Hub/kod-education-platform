using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// A saved route.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether every author of the organization uses it.</param>
/// <param name="Signature">The signature every signer makes, or null when each document takes the one of its file.</param>
/// <param name="Stages">The stages in order.</param>
/// <param name="CanEdit">Whether the user may change, share and delete it.</param>
/// <param name="ForTypeId">The type of documents a base route is written for, or null for any.</param>
/// <param name="Revision">The revision a change of the route names.</param>
public sealed record SavedRouteDto(
    Guid Id,
    string Name,
    bool IsShared,
    SignatureProfileDto? Signature,
    IReadOnlyList<SavedRouteStageDto> Stages,
    bool CanEdit,
    Guid? ForTypeId,
    string Revision);
