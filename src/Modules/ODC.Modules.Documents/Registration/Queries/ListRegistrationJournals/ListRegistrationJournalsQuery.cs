using ODC.Modules.Documents.Registration.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.ListRegistrationJournals;

/// <summary>
/// The journals whose books the user reads; every journal for whoever keeps them or the types of documents, which
/// name them.
/// </summary>
[RequirePermission(Permissions.Documents.Register, Permissions.Documents.Manage, Permissions.Documents.ManageJournals, Permissions.Documents.ManageTypes)]
public sealed record ListRegistrationJournalsQuery : IQuery<IReadOnlyList<RegistrationJournalDto>>;
