using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Commands.RegisterDocument;

/// <summary>
/// Registers a document in a journal: it gets the next index.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="JournalId">The journal.</param>
/// <param name="Facts">What the registrar writes of it.</param>
/// <param name="AnswersDocumentId">The incoming document an outgoing one answers.</param>
[RequirePermission(Permissions.Documents.Register)]
public sealed record RegisterDocumentCommand(Guid DocumentId, Guid JournalId, RegistrationFacts Facts, Guid? AnswersDocumentId) : ICommand<Result>;
