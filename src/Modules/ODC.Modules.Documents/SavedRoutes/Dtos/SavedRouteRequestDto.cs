using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.SavedRoutes.Domain;

namespace ODC.Modules.Documents.SavedRoutes.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/saved-routes</c> and <c>PUT /api/v1/saved-routes/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether it is a base route of the organization, offered to every author (needs <c>documents.routes</c>).</param>
/// <param name="SigningMode">The signing order.</param>
/// <param name="SignatureFormat">The signature format (none: each document takes the one of its file).</param>
/// <param name="SignaturePackaging">The packaging, CAdES only (none: enveloped).</param>
/// <param name="SignatureLevel">The signature level (none: the default of the format).</param>
/// <param name="SignerIds">The signers in signing order.</param>
public sealed record SavedRouteRequestDto(
    [Display(Name = "Назва")][Required][MaxLength(SavedRoute.NameMaxLength)] string Name,
    bool IsShared,
    [Display(Name = "Порядок підписання")][Required] SigningMode? SigningMode,
    SignatureFormat? SignatureFormat,
    SignaturePackaging? SignaturePackaging,
    [Display(Name = "Рівень підпису")][MaxLength(SignatureChain.LevelMaxLength)] string? SignatureLevel,
    [Display(Name = "Підписанти")][Required][MinLength(1)][MaxLength(Document.MaxSigners)] IReadOnlyList<Guid> SignerIds);
