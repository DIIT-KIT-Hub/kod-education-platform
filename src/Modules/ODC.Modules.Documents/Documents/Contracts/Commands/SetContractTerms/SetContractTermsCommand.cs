using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;

/// <summary>
/// Fills in or changes the card of a contract. The rules of who does it and when are the handler's (<c>ContractDesk</c>): the
/// responsible person, who may hold no other permission, carries over a supplementary agreement by it too.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Values">The terms.</param>
/// <param name="ShownChangedAt">When the card the user was shown had been changed last; none when there was none.</param>
/// <param name="BasisId">The supplementary agreement the change comes from.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record SetContractTermsCommand(Guid Id, ContractTermValues Values, DateTimeOffset? ShownChangedAt = null, Guid? BasisId = null) : ICommand<Result>;
