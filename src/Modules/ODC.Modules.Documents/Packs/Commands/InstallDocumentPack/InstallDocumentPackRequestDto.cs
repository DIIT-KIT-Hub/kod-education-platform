using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;

/// <summary>
/// Body of <c>POST /api/v1/document-packs/{id}/installation</c>: what the person chose in the preview.
/// </summary>
/// <param name="Codes">The codes of the types to create.</param>
/// <param name="IncludeRoute">Whether to create the base route too.</param>
public sealed record InstallDocumentPackRequestDto(
    [Display(Name = "Види документів")][Required][MaxLength(DocumentType.MaxTypes)] IReadOnlyList<string> Codes,
    bool IncludeRoute);
