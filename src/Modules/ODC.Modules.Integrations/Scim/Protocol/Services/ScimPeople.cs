using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// What the addresses of one person share.
/// </summary>
internal static class ScimPeople
{
    /// <summary>
    /// Reads the identifier of an address: a text that is none is nobody's, answered like any other unknown one.
    /// </summary>
    /// <param name="id">The text.</param>
    /// <returns>The identifier, or the empty one.</returns>
    public static Guid IdOf(string id) => Guid.TryParse(id, out var parsed) ? parsed : Guid.Empty;

    /// <summary>
    /// Reads the version a change was made from.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The condition, or <see langword="null"/> without one.</returns>
    public static string? IfMatchOf(HttpRequest request)
        => request.Headers.IfMatch is { Count: > 0 } condition ? condition.ToString() : null;

    /// <summary>
    /// Answers with a person or a refusal.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="account">The account.</param>
    /// <param name="address">The base address.</param>
    /// <returns>The answer.</returns>
    public static IResult Answer(HttpContext context, Result<ProvisionedAccountDto> account, ScimAddress address)
    {
        if (!account.IsSuccess)
        {
            return ScimAnswers.Refuse(context, account.Error);
        }

        context.Response.Headers.ETag = ScimVersions.Tag(account.Value.Version);
        return ScimAnswers.Json(ScimResources.User(account.Value, address.Build()));
    }
}
