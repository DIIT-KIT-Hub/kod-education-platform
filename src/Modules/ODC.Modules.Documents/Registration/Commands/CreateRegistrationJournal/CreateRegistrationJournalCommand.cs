using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;

/// <summary>
/// Adds a journal of the organization's own.
/// </summary>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
/// <param name="Flow">The flow of the documents it takes.</param>
/// <param name="Settings">The rest.</param>
[RequirePermission(Permissions.Documents.ManageJournals)]
public sealed record CreateRegistrationJournalCommand(string Code, string Name, DocumentFlow Flow, RegistrationJournalSettingsDto Settings) : ICommand<Result<Guid>>;
