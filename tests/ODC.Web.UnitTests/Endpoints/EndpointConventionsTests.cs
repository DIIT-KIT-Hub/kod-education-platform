using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using ODC.Platform.Endpoints;

namespace ODC.Web.UnitTests.Endpoints;

/// <summary>
/// The conventions of the API's endpoints (ADR 0007): a class per address beside its use case, mapped once by the group of
/// its feature, and what the group of the modules (<see cref="ApiEndpoints"/>) changes of how a body is refused. The
/// behaviour over HTTP is in the integration tests (<c>RequestBindingTests</c>).
/// </summary>
public sealed class EndpointConventionsTests
{
    /// <summary>
    /// An endpoint class nobody lists in its group would answer 404 for ever, and two at one address would be ambiguous. One class
    /// may stand at several addresses: the relay of the signers is that of the visitors too.
    /// </summary>
    /// <returns>The task.</returns>
    [Fact]
    public async Task Every_endpoint_class_is_mapped_and_no_address_twice()
    {
        await using var pipeline = new RealPipeline();
        var endpoints = pipeline.Endpoints().Where(static endpoint => EndpointParameters.HandlerOf(endpoint) is not null).ToList();
        var mapped = endpoints.ToLookup(static endpoint => EndpointParameters.HandlerOf(endpoint)!.DeclaringType!);

        Assert.True(mapped.Count > 100);
        Assert.Empty(ServerAssemblies.Endpoints().Where(type => !mapped[type].Any()).Select(static type => type.FullName));
        Assert.Empty(mapped.Select(static group => group.Key).Where(static type => !typeof(IEndpoint).IsAssignableFrom(type)).Select(static type => type.FullName));
        Assert.Empty(endpoints
            .SelectMany(static endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => $"{method} {endpoint.RoutePattern.RawText}"))
            .GroupBy(static address => address, StringComparer.OrdinalIgnoreCase)
            .Where(static group => group.Count() > 1)
            .Select(static group => group.Key));
    }

    [Fact]
    public void An_endpoint_is_named_after_what_it_does_and_keeps_no_state()
    {
        Assert.Empty(ServerAssemblies.Endpoints().Where(static type => !type.Name.EndsWith("Endpoint", StringComparison.Ordinal)).Select(static type => type.FullName));
        Assert.Empty(ServerAssemblies.Endpoints()
            .SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(static field => !field.IsLiteral)
            .Select(static field => $"{field.DeclaringType!.Name}.{field.Name}"));
    }

    [Fact]
    public async Task Every_endpoint_of_the_modules_belongs_to_a_section_of_the_api()
    {
        await using var pipeline = new RealPipeline();

        Assert.Empty(pipeline.Endpoints()
            .Where(static endpoint => EndpointParameters.HandlerOf(endpoint) is not null && endpoint.Metadata.GetMetadata<ITagsMetadata>()?.Tags is not [_])
            .Select(static endpoint => endpoint.DisplayName));
    }

    [Fact]
    public async Task An_address_that_reads_a_body_is_chosen_whatever_the_media_type()
    {
        await using var pipeline = new RealPipeline();
        var reading = pipeline.Endpoints()
            .Where(static endpoint => EndpointParameters.HandlerOf(endpoint) is not null)
            .Select(static endpoint => (endpoint.DisplayName, Accepts: endpoint.Metadata.GetMetadata<IAcceptsMetadata>()))
            .Where(static pair => pair.Accepts is not null)
            .ToList();

        Assert.NotEmpty(reading);
        Assert.Empty(reading.Where(static pair => !pair.Accepts!.ContentTypes.Contains(RequestBodies.AnyMediaType)).Select(static pair => pair.DisplayName));
    }

    [Fact]
    public async Task A_bare_refusal_of_a_body_gets_its_code()
    {
        var builder = Reading(static context =>
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return Task.CompletedTask;
        });

        Assert.Contains(ApiEndpoints.UnreadableCode, await AnswerAsync(builder, StatusCodes.Status413PayloadTooLarge), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_of_the_endpoint_itself_stays_as_it_is()
    {
        var builder = Reading(static context =>
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "text/plain";
            return context.Response.WriteAsync("own");
        });

        Assert.Equal("own", await AnswerAsync(builder, StatusCodes.Status400BadRequest));
    }

    [Fact]
    public void An_address_that_reads_no_body_is_left_alone()
    {
        RequestDelegate handle = static _ => Task.CompletedTask;
        var builder = new RouteEndpointBuilder(handle, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("/x"), 0);

        RequestBodies.Finish(builder);

        Assert.Same(handle, builder.RequestDelegate);
        Assert.Empty(builder.Metadata);
    }

    /// <summary>
    /// An address that accepts JSON, finished by the convention.
    /// </summary>
    /// <param name="handle">What it does.</param>
    /// <returns>The endpoint.</returns>
    private static RouteEndpointBuilder Reading(RequestDelegate handle)
    {
        var builder = new RouteEndpointBuilder(handle, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("/x"), 0);
        builder.Metadata.Add(new AcceptsMetadata(["application/json"], typeof(string)));
        RequestBodies.Finish(builder);
        return builder;
    }

    /// <summary>
    /// Runs an endpoint and reads its answer.
    /// </summary>
    /// <param name="builder">The endpoint.</param>
    /// <param name="status">The status it must have.</param>
    /// <returns>The body.</returns>
    private static async Task<string> AnswerAsync(EndpointBuilder builder, int status)
    {
        await using var pipeline = new RealPipeline();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = pipeline.App.Services };
        context.Response.Body = body;
        await builder.RequestDelegate!(context);

        Assert.Equal(status, context.Response.StatusCode);
        return Encoding.UTF8.GetString(body.ToArray());
    }
}
