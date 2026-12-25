using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.CheckIncomingDuplicate;

/// <summary>
/// Looks for an earlier registration of the same document of a correspondent, while the form is being filled in.
/// </summary>
/// <param name="Facts">The correspondent, the number and the date.</param>
[RequirePermission(Permissions.Documents.Register)]
public sealed record CheckIncomingDuplicateQuery(RegistrationFacts Facts) : IQuery<Result<IncomingDuplicateDto>>;
