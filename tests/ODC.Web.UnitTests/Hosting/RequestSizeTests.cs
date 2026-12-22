using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The sizes of the requests (audit RATE-12): small for every address, larger only where an action says so — and every
/// action that takes a file does, or the uploads would stop at the small limit.
/// </summary>
public sealed class RequestSizeTests
{
    [Fact]
    public async Task A_request_is_small_unless_its_action_takes_more()
    {
        await using var pipeline = new RealPipeline();
        Assert.Equal(WebServiceCollectionExtensions.MaxRequestSize, pipeline.App.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits.MaxRequestBodySize);

        var actions = pipeline.Endpoints()
            .Select(static endpoint => (Endpoint: endpoint, Action: endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()))
            .Where(static pair => pair.Action is not null)
            .ToList();
        var uploads = actions.Where(static pair => pair.Action!.Parameters.Any(static p => TakesFiles(p.ParameterType))).ToList();

        Assert.NotEmpty(uploads);
        Assert.All(uploads, static pair => Assert.True(LimitOf(pair.Endpoint) > WebServiceCollectionExtensions.MaxRequestSize, pair.Action!.DisplayName));
        foreach (var name in new[] { "RelayAsync", "ConfirmTaxNumberAsync", "SaveSignedFileAsync" })
        {
            Assert.All(actions.Where(pair => pair.Action!.MethodInfo.Name == name), pair => Assert.True(LimitOf(pair.Endpoint) > WebServiceCollectionExtensions.MaxRequestSize, name));
            Assert.Contains(actions, pair => pair.Action!.MethodInfo.Name == name);
        }
    }

    /// <summary>
    /// Whether a parameter takes files, itself or in a field.
    /// </summary>
    /// <param name="type">The type of the parameter.</param>
    /// <returns>The result.</returns>
    private static bool TakesFiles(Type type)
        => IsFile(type) || (type.Namespace?.StartsWith("ODC.", StringComparison.Ordinal) == true && type.GetProperties().Any(static p => IsFile(p.PropertyType)));

    /// <summary>
    /// Whether a type is a file of a form or a list of them.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The result.</returns>
    private static bool IsFile(Type type) => typeof(IFormFile).IsAssignableFrom(type) || typeof(IFormFileCollection).IsAssignableFrom(type) || typeof(IEnumerable<IFormFile>).IsAssignableFrom(type);

    /// <summary>
    /// The size an endpoint takes.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The bytes, or null when it names none.</returns>
    private static long? LimitOf(Endpoint endpoint) => endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;
}
