using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.SignerGroups.Dtos;

namespace ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;

/// <summary>
/// Body of <c>PUT /api/v1/signer-groups/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="MemberIds">The people of the group.</param>
/// <param name="Revision">The revision of the group the change was made from.</param>
public sealed record UpdateSignerGroupRequestDto(
    string Name,
    IReadOnlyList<Guid> MemberIds,
    [Display(Name = "Версія запису")][Required] string? Revision) : SignerGroupRequestDto(Name, MemberIds);
