using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Commands.DeleteRegistrationJournal;

/// <summary>
/// Deletes an own journal nothing was registered in.
/// </summary>
/// <param name="Id">The journal.</param>
[RequirePermission(Permissions.Documents.ManageJournals)]
public sealed record DeleteRegistrationJournalCommand(Guid Id) : ICommand<Result>;
