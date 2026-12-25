using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.ListAwaitingRegistration;

/// <summary>
/// The documents that wait for a registrar: those the user sees and may register.
/// </summary>
/// <param name="Paging">The page and the search.</param>
[RequirePermission(Permissions.Documents.Register)]
public sealed record ListAwaitingRegistrationQuery(PageRequest Paging) : IQuery<PagedResult<AwaitingRegistrationDto>>;
