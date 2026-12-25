using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;

/// <summary>
/// Writes a list of resolutions into a file.
/// </summary>
/// <param name="Format">The file format.</param>
/// <param name="Scope">Whose resolutions.</param>
/// <param name="State">The state filter.</param>
/// <param name="Search">The searched text.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ExportResolutionsQuery(RegisterFormat Format, ResolutionListScope Scope, ResolutionListState? State, string? Search) : IQuery<Result<DownloadableFile>>;
