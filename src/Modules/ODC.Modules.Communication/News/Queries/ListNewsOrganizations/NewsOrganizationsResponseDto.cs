using ODC.SharedKernel.Models;

namespace ODC.Modules.Communication.News.Queries.ListNewsOrganizations;

/// <summary>
/// Where the user may publish news.
/// </summary>
/// <param name="Organizations">The organizations whose news the user manages.</param>
/// <param name="CabinetWide">Whether the user may also publish for the whole cabinet (no organization).</param>
public sealed record NewsOrganizationsResponseDto(IReadOnlyList<UnitOptionDto> Organizations, bool CabinetWide);
