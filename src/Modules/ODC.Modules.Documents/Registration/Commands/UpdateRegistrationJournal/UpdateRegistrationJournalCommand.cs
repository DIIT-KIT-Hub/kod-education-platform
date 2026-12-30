using ODC.Modules.Documents.Registration.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Commands.UpdateRegistrationJournal;

/// <summary>
/// Changes a journal. Its code and flow stay, and so do the indexes given before.
/// </summary>
/// <param name="Id">The journal.</param>
/// <param name="Name">The name.</param>
/// <param name="Settings">The rest.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Documents.ManageJournals)]
public sealed record UpdateRegistrationJournalCommand(Guid Id, string Name, RegistrationJournalSettingsDto Settings, string? Revision = null) : ICommand<Result>;
