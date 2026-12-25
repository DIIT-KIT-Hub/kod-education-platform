using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Search.Commands.RebuildSearchIndex;

/// <summary>
/// Has the files of the documents the user manages read again. The texts read before are searched until then.
/// </summary>
[RequirePermission(Permissions.Documents.Manage)]
public sealed record RebuildSearchIndexCommand : ICommand<Result>;
