using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.LinkAppealAnswer;

/// <summary>
/// Names the document that answers an appeal: its executor or its manager, of the documents they see.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View, Permissions.Appeals.View, Permissions.Appeals.Manage)]
public sealed record LinkAppealAnswerCommand(Guid Id, Guid DocumentId, int Revision) : ICommand<Result>;
