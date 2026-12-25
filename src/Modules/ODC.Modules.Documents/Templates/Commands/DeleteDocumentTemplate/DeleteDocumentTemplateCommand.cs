using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Templates.Commands.DeleteDocumentTemplate;

/// <summary>
/// Deletes a template no document was made from.
/// </summary>
/// <param name="Id">The template.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record DeleteDocumentTemplateCommand(Guid Id) : ICommand<Result>;
