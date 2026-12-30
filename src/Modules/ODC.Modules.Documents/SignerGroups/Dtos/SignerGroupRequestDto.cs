using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.SignerGroups.Domain;

namespace ODC.Modules.Documents.SignerGroups.Dtos;

/// <summary>
/// The data of a group of signers; the body of <c>POST /api/v1/signer-groups</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="MemberIds">The people of the group.</param>
public record SignerGroupRequestDto(
    [Display(Name = "Назва")][Required][MaxLength(SignerGroup.NameMaxLength)] string Name,
    [Display(Name = "Учасники групи")][Required][MaxLength(SignerGroup.MaxMembers)] IReadOnlyList<Guid> MemberIds);
