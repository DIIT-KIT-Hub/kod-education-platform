using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SavedRoutes.Dtos;

namespace ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;

/// <summary>
/// Body of <c>PUT /api/v1/saved-routes/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether it is a base route of the organization, offered to every author (needs <c>documents.routes</c>).</param>
/// <param name="SignatureFormat">The signature format (none: each document takes the one of its file).</param>
/// <param name="SignaturePackaging">The packaging, CAdES only (none: enveloped).</param>
/// <param name="SignatureLevel">The signature level (none: the default of the format).</param>
/// <param name="Stages">The stages in order.</param>
/// <param name="SignatureInternational">Whether the documents go to recipients in the EU (then the format is named: PAdES or ASiC-E, at B-LT or B-LTA).</param>
/// <param name="Revision">The revision of the route the change was made from.</param>
/// <param name="ForTypeId">The type of documents a base route is written for (none: any).</param>
public sealed record UpdateSavedRouteRequestDto(
    string Name,
    bool? IsShared,
    SignatureFormat? SignatureFormat,
    SignaturePackaging? SignaturePackaging,
    string? SignatureLevel,
    IReadOnlyList<RouteStageInputDto> Stages,
    bool? SignatureInternational,
    [Display(Name = "Версія запису")][Required] string? Revision,
    Guid? ForTypeId = null) : SavedRouteRequestDto(Name, IsShared, SignatureFormat, SignaturePackaging, SignatureLevel, Stages, SignatureInternational, ForTypeId);
