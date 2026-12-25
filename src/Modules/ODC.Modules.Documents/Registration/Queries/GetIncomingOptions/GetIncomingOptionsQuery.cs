using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.GetIncomingOptions;

/// <summary>
/// The units and journals the user registers incoming documents in.
/// </summary>
[RequirePermission(Permissions.Documents.Register)]
public sealed record GetIncomingOptionsQuery : IQuery<IncomingOptionsDto>;
