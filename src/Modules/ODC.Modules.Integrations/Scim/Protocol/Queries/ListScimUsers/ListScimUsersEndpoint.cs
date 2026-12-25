using System.Globalization;
using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimUsers;

/// <summary>
/// <c>GET /api/v1/scim/v2/Users</c>.
/// </summary>
internal sealed class ListScimUsersEndpoint : IEndpoint
{
    /// <summary>
    /// How many people a page has when the request does not say.
    /// </summary>
    private const int DefaultCount = 100;

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("Users", HandleAsync);

    /// <summary>
    /// Lists the people the connection keeps, all of them or the one a filter names. It binds nothing of the address: the
    /// protocol has a refusal of its own for a number that is none.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="address">The base address.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<IResult> HandleAsync(
        HttpContext context,
        ScimAddress address,
        IRequestHandler<ListScimUsersQuery, Result<ProvisionedPageDto>> handler,
        CancellationToken cancellationToken)
    {
        if (ReadNumber(context.Request, "startIndex", 1) is not { } start)
        {
            return ScimAnswers.Refuse(context, ScimErrors.Value("startIndex"));
        }

        if (ReadNumber(context.Request, "count", DefaultCount) is not { } count)
        {
            return ScimAnswers.Refuse(context, ScimErrors.Value("count"));
        }

        // Less than the first place is the first one, and less than nothing is nothing (RFC 7644, §3.4.2.4).
        var first = Math.Max(start, 1);
        var filter = context.Request.Query["filter"] is { Count: > 0 } given ? given.ToString() : null;
        var page = await handler.HandleAsync(new ListScimUsersQuery(context.User.ScimConnectionId ?? Guid.Empty, filter, first, Math.Max(count, 0)), cancellationToken);
        if (!page.IsSuccess)
        {
            return ScimAnswers.Refuse(context, page.Error);
        }

        var baseUrl = address.Build();
        return ScimAnswers.Json(ScimResources.List(page.Value.Items.Select(a => ScimResources.User(a, baseUrl)), page.Value.Total, first));
    }

    /// <summary>
    /// Reads a number of the query.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="name">Its name.</param>
    /// <param name="missing">What a missing one means.</param>
    /// <returns>The number, or <see langword="null"/> for a text that is none.</returns>
    private static int? ReadNumber(HttpRequest request, string name, int missing)
    {
        if (request.Query[name] is not { Count: > 0 } text)
        {
            return missing;
        }

        return int.TryParse(text.ToString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
