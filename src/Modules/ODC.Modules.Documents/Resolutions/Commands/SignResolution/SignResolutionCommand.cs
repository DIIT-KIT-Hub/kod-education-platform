using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.SignResolution;

/// <summary>
/// Signs a resolution: its author, with a qualified signature of the statement the cabinet wrote.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="Token">The token of the statement.</param>
/// <param name="Signature">The base64 of the enveloped CAdES signature.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record SignResolutionCommand(Guid Id, string Token, string Signature) : ICommand<Result>;
