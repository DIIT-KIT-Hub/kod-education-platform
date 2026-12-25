using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Import.Commands.RecheckImport;

/// <summary>
/// Checks the signatures of an imported document again, with the trust list and the status of the certificates of today.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record RecheckImportCommand(Guid Id) : ICommand<Result>;
