using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SavedRoutes.Domain;

namespace ODC.Modules.Documents.SavedRoutes.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/saved-routes</c> and <c>PUT /api/v1/saved-routes/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether it is a base route of the organization, offered to every author (needs <c>documents.routes</c>).</param>
/// <param name="SignatureFormat">The signature format (none: each document takes the one of its file).</param>
/// <param name="SignaturePackaging">The packaging, CAdES only (none: enveloped).</param>
/// <param name="SignatureLevel">The signature level (none: the default of the format).</param>
/// <param name="Stages">The stages in order.</param>
/// <param name="SignatureInternational">Whether the documents go to recipients in the EU (then the format is named: PAdES or ASiC-E, at B-LT or B-LTA).</param>
/// <param name="ForTypeId">The type of documents a base route is written for (none: any): the conditions of its stages may ask of its own fields
/// and, for a contract, of the amount.</param>
public sealed record SavedRouteRequestDto(
    [Display(Name = "Назва")][Required][MaxLength(SavedRoute.NameMaxLength)] string Name,
    [Display(Name = "Базовий маршрут")][Required] bool? IsShared,
    SignatureFormat? SignatureFormat,
    SignaturePackaging? SignaturePackaging,
    [Display(Name = "Рівень підпису")][MaxLength(SignatureChain.LevelMaxLength)] string? SignatureLevel,
    [Display(Name = "Етапи маршруту")][Required][MinLength(1)][MaxLength(Document.MaxSigners)] IReadOnlyList<RouteStageInputDto> Stages,
    [Display(Name = "Підпис для отримувачів у ЄС")][Required] bool? SignatureInternational,
    [Display(Name = "Вид документа")] Guid? ForTypeId = null);
