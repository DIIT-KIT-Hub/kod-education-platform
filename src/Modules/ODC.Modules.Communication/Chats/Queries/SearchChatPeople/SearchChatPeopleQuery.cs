using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Models;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Queries.SearchChatPeople;

/// <summary>
/// The request.
/// </summary>
/// <param name="Term">The term.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record SearchChatPeopleQuery(string? Term) : IQuery<IReadOnlyList<UserLookupItemDto>>;
