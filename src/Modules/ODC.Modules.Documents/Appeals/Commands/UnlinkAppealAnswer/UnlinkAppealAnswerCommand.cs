using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.UnlinkAppealAnswer;

/// <summary>
/// Takes the document that answers an appeal off, while it is not signed.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View, Permissions.Appeals.View, Permissions.Appeals.Manage)]
public sealed record UnlinkAppealAnswerCommand(Guid Id, int Revision) : ICommand<Result>;
