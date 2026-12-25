using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Commands.UpdateDocumentRegistration;

/// <summary>
/// Corrects what a journal says of a document. Its index and day never change.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Facts">What the registrar writes of it now.</param>
[RequirePermission(Permissions.Documents.Register)]
public sealed record UpdateDocumentRegistrationCommand(Guid DocumentId, RegistrationFacts Facts) : ICommand<Result>;
