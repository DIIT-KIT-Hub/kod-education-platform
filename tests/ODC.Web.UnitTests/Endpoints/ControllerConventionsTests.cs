using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Paging;

namespace ODC.Web.UnitTests.Endpoints;

/// <summary>
/// What the cabinet changes of how MVC finds its controllers and reads a request (<see cref="ApiControllers"/>). The
/// behaviour over HTTP is in the integration tests (<c>RequestBindingTests</c>).
/// </summary>
public sealed class ControllerConventionsTests
{
    [Fact]
    public async Task A_number_of_a_form_is_read_the_same_whatever_the_language()
    {
        // The tests run in uk-UA, where 0.5 is no number.
        var providers = await ReadAsync(new FormFeature(new FormCollection(new Dictionary<string, StringValues> { ["x"] = "0.5" })), BindingSource.Form);

        var value = Assert.Single(providers).GetValue("x");
        Assert.Equal("0.5", value.FirstValue);
        Assert.Equal(System.Globalization.CultureInfo.InvariantCulture, value.Culture);
    }

    [Fact]
    public async Task A_form_larger_than_its_action_allows_keeps_its_own_status()
    {
        var refusal = new BadHttpRequestException("Too large", StatusCodes.Status413PayloadTooLarge);

        Assert.Same(refusal, await Assert.ThrowsAsync<BadHttpRequestException>(() => ReadAsync(new BrokenForm(refusal), BindingSource.Form)));
    }

    [Fact]
    public async Task A_broken_form_is_a_request_that_cannot_be_read()
        => await Assert.ThrowsAsync<ValueProviderException>(() => ReadAsync(new BrokenForm(new InvalidDataException("No boundary")), BindingSource.FormFile));

    [Fact]
    public async Task An_action_that_takes_no_form_leaves_the_body_unread()
        => Assert.Empty(await ReadAsync(new BrokenForm(new InvalidOperationException("Read")), BindingSource.Query));

    [Fact]
    public void The_controllers_are_found_though_they_are_internal_and_the_base_is_none()
    {
        Assert.False(ApiControllers.IsController(typeof(ApiControllerBase)));
        Assert.False(ApiControllers.IsController(typeof(ControllerConventionsTests)));
        Assert.All(ServerAssemblies.Controllers(), static type => Assert.True(ApiControllers.IsController(type) && !type.IsVisible));
    }

    [Fact]
    public void A_controller_declares_no_constants_and_no_static_state()
    {
        var declared = ServerAssemblies.Controllers().Append(typeof(ApiControllerBase))
            .SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Select(static field => $"{field.DeclaringType!.Name}.{field.Name}");

        Assert.Empty(declared);
    }

    [Fact]
    public async Task Every_public_method_of_a_controller_is_mapped()
    {
        await using var pipeline = new RealPipeline();
        var mapped = pipeline.Endpoints()
            .Select(static e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()?.MethodInfo)
            .OfType<MethodInfo>()
            .ToHashSet();
        var written = ServerAssemblies.Controllers()
            .SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .ToList();

        Assert.True(written.Count > 100);
        Assert.Empty(written.Where(method => !mapped.Contains(method)).Select(static m => $"{m.DeclaringType!.Name}.{m.Name}"));
    }

    [Fact]
    public async Task The_description_keeps_a_form_model_whole_and_offers_no_computed_value()
    {
        await using var pipeline = new RealPipeline();
        var described = pipeline.App.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items
            .SelectMany(static group => group.Items)
            .SelectMany(static api => api.ParameterDescriptions.Select(parameter => (Api: $"{api.HttpMethod} {api.RelativePath}", Parameter: parameter)))
            .ToList();

        // The client's types are made of this description: the fields of a form with their rules, and a filter as it is read.
        Assert.Contains(described, static d => d.Parameter.Source == BindingSource.Form && d.Parameter.Type == typeof(CreateDocumentFormDto));
        Assert.Contains(described, static d => d.Parameter.Name == nameof(PageRequest.PageSize));
        Assert.DoesNotContain(described, static d => d.Parameter.Name == nameof(PageRequest.CurrentPageSize));
        Assert.Empty(described
            .Where(static d => d.Parameter.Source == BindingSource.Form && d.Parameter.ModelMetadata?.ContainerType is not null)
            .Select(static d => $"{d.Api}: {d.Parameter.Name}"));
    }

    /// <summary>
    /// Reads the form of a request for an action with one parameter.
    /// </summary>
    /// <param name="form">The form of the request.</param>
    /// <param name="source">Where the action's parameter comes from.</param>
    /// <returns>The providers of its values.</returns>
    private static async Task<IList<IValueProvider>> ReadAsync(IFormFeature form, BindingSource source)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = HttpMethods.Post;
        http.Request.ContentType = "multipart/form-data; boundary=x";
        http.Features.Set(form);
        var action = new ActionDescriptor
        {
            Parameters = [new ParameterDescriptor { Name = "value", ParameterType = typeof(string), BindingInfo = new BindingInfo { BindingSource = source } }],
        };
        var context = new ValueProviderFactoryContext(new ActionContext(http, new RouteData(), action));
        await new InvariantFormValues().CreateValueProviderAsync(context);
        return context.ValueProviders;
    }

    /// <summary>
    /// A form whose reading fails.
    /// </summary>
    /// <param name="failure">The failure.</param>
    private sealed class BrokenForm(Exception failure) : IFormFeature
    {
        /// <inheritdoc />
        public bool HasFormContentType => true;

        /// <inheritdoc />
        public IFormCollection? Form { get; set; }

        /// <inheritdoc />
        public IFormCollection ReadForm() => throw failure;

        /// <inheritdoc />
        public Task<IFormCollection> ReadFormAsync(CancellationToken cancellationToken) => Task.FromException<IFormCollection>(failure);
    }
}
