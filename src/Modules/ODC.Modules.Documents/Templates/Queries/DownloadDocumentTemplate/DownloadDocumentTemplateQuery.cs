using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Templates.Queries.DownloadDocumentTemplate;

/// <summary>
/// The file of a template, for whoever keeps the types.
/// </summary>
/// <param name="Id">The template.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record DownloadDocumentTemplateQuery(Guid Id) : IQuery<Result<DownloadableFile>>;
