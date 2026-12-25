using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealOptions;

/// <summary>
/// What the forms and the filters of the appeals offer the user.
/// </summary>
/// <param name="CanManage">Whether they register and manage appeals.</param>
/// <param name="CanReport">Whether they read the report.</param>
/// <param name="RegistrationUnits">The units they register appeals for.</param>
/// <param name="ResponsibleUnits">The units an appeal may be given to.</param>
/// <param name="Units">The units whose appeals they read, for the filter.</param>
/// <param name="Topics">The topics, those no longer offered too.</param>
public sealed record AppealOptionsDto(
    bool CanManage,
    bool CanReport,
    IReadOnlyList<UnitOptionDto> RegistrationUnits,
    IReadOnlyList<UnitOptionDto> ResponsibleUnits,
    IReadOnlyList<UnitOptionDto> Units,
    IReadOnlyList<AppealTopicDto> Topics);
