using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Mcp.Queries.AnswerMcpMessage;
using ODC.Modules.Integrations.Mcp.Services;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.UnitTests.Mcp;

/// <summary>
/// What guards the MCP address itself.
/// </summary>
public sealed class McpAddressTests
{
    [Fact]
    public async Task Every_method_is_for_keys_with_the_scope_alone_and_limited_per_key()
    {
        await using var pipeline = new RealPipeline();
        var endpoints = pipeline.Endpoints().Where(static e => e.RoutePattern.RawText!.Trim('/') == "api/v1/mcp").ToList();

        Assert.Equal(["DELETE", "GET", "POST"], endpoints.SelectMany(static e => e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods).Order(StringComparer.Ordinal));
        Assert.All(endpoints, static e =>
        {
            Assert.Equal(ApiKeyScopes.Mcp, e.Metadata.GetMetadata<ApiKeyOnlyAttribute>()?.Scope);
            Assert.Equal(IntegrationRateLimitPolicies.Mcp, e.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
        });
    }

    [Fact]
    public void A_batch_beyond_the_limit_gets_the_answer_of_the_limit_of_the_address()
    {
        var context = new DefaultHttpContext();

        var result = AnswerMcpMessageEndpoint.ToResult(context.Response, new McpAnswer(StatusCodes.Status429TooManyRequests, null) { RetryAfter = TimeSpan.FromSeconds(41.2) });

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal((429, "Забагато запитів. Спробуйте трохи пізніше."), (problem.StatusCode, problem.ProblemDetails.Detail));
        Assert.Equal("too_many_requests", problem.ProblemDetails.Extensions["code"]);
        Assert.Equal("42", context.Response.Headers.RetryAfter.ToString());
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("https://odc.example.com", false)]
    [InlineData("https://odc.example.com:8443", true)]
    [InlineData("http://odc.example.com", true)]
    [InlineData("https://evil.example.com", true)]
    [InlineData("null", true)]
    public void A_page_of_another_site_is_foreign(string origin, bool isForeign)
        => Assert.Equal(isForeign, AnswerMcpMessageEndpoint.IsForeign(origin, "https://odc.example.com/"));
}
