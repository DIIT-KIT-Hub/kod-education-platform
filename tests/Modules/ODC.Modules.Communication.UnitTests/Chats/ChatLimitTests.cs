using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.News.Discussion.Services;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// What one person may write to many has a limit of its own (review R4-C04): every address that changes a chat, or the
/// reason it needs none.
/// </summary>
public sealed class ChatLimitTests
{
    /// <summary>
    /// The policies of the addresses that change something others see.
    /// </summary>
    private static readonly Dictionary<string, string> Limited = new(StringComparer.Ordinal)
    {
        ["POST api/v1/chats"] = ChatRateLimitPolicies.ChatGroups,
        ["POST api/v1/chats/direct"] = ChatRateLimitPolicies.ChatChanges,
        ["POST api/v1/chats/{id:guid}/members"] = ChatRateLimitPolicies.ChatChanges,
        ["DELETE api/v1/chats/{id:guid}/members/{userId:guid}"] = ChatRateLimitPolicies.ChatChanges,
        ["PUT api/v1/chats/{id:guid}/title"] = ChatRateLimitPolicies.ChatChanges,
        ["POST api/v1/chats/{id:guid}/messages"] = ChatRateLimitPolicies.ChatMessages,
        ["PUT api/v1/chats/{id:guid}/messages/{messageId:guid}"] = ChatRateLimitPolicies.ChatMessages,
        ["POST api/v1/chats/{id:guid}/forward"] = ChatRateLimitPolicies.ChatMessages,
        ["POST api/v1/chats/{id:guid}/messages/{messageId:guid}/reactions/{kind}"] = ChatRateLimitPolicies.ChatReactions,
    };

    /// <summary>
    /// The addresses under the general limit alone: they only take away what is there, or change what the person sees.
    /// </summary>
    private static readonly HashSet<string> General =
    [
        "DELETE api/v1/chats/{id:guid}",
        "DELETE api/v1/chats/{id:guid}/messages/{messageId:guid}",
        "POST api/v1/chats/{id:guid}/messages/{messageId:guid}/hide",
        "POST api/v1/chats/{id:guid}/clear",
        "PUT api/v1/chats/{id:guid}/read",
    ];

    [Fact]
    public async Task Every_change_of_a_chat_has_its_limit()
    {
        await using var pipeline = new RealPipeline();

        var changes = PoliciesOf(pipeline, "api/v1/chats");

        Assert.Equal(Limited.Keys.Concat(General).Order(StringComparer.Ordinal), changes.Keys.Order(StringComparer.Ordinal));
        Assert.All(Limited, limit => Assert.Equal(limit.Value, changes[limit.Key]));
        Assert.All(General, address => Assert.Null(changes[address]));
    }

    [Fact]
    public async Task An_edited_comment_counts_like_a_new_one()
    {
        await using var pipeline = new RealPipeline();

        var edits = PoliciesOf(pipeline, "api/v1/news").Where(static c => c.Key.StartsWith("PUT ", StringComparison.Ordinal) && c.Key.EndsWith("/comments/{commentId:guid}", StringComparison.Ordinal));

        Assert.Equal(DiscussionRateLimitPolicies.NewsComments, Assert.Single(edits).Value);
    }

    /// <summary>
    /// The rate limit policies of the addresses that change something.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <param name="root">The beginning of the addresses.</param>
    /// <returns>The policy, or <see langword="null"/>, by the method and the address.</returns>
    private static Dictionary<string, string?> PoliciesOf(RealPipeline pipeline, string root)
        => pipeline.Endpoints()
            .Where(e => $"{e.RoutePattern.RawText!.Trim('/')}/".StartsWith(root + "/", StringComparison.Ordinal))
            .Select(static e => (Address: $"{e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single()} {e.RoutePattern.RawText!.Trim('/')}", Policy: e.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName))
            .Where(static e => !e.Address.StartsWith("GET ", StringComparison.Ordinal))
            .ToDictionary(static e => e.Address, static e => e.Policy, StringComparer.Ordinal);
}
