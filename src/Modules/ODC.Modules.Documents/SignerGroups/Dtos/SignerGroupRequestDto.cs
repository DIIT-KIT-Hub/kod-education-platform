using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.SignerGroups.Domain;

namespace ODC.Modules.Documents.SignerGroups.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/signer-groups</c> and <c>PUT /api/v1/signer-groups/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="MemberIds">The people of the group.</param>
public sealed record SignerGroupRequestDto(
    [Display(Name = "Назва")][Required][MaxLength(SignerGroup.NameMaxLength)] string Name,
    [Display(Name = "Учасники групи")][Required][MaxLength(SignerGroup.MaxMembers)] IReadOnlyList<Guid> MemberIds);
