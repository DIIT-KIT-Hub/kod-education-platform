using ODC.Modules.Documents.Templates.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Templates.Queries.ListTemplateFields;

/// <summary>
/// The places a template of a type may hold.
/// </summary>
/// <param name="TypeId">The type.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record ListTemplateFieldsQuery(Guid TypeId) : IQuery<Result<IReadOnlyList<TemplateFieldDto>>>;
