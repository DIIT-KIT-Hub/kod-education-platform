using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ODC.UnitTests.Support;

/// <summary>
/// What the actions of the controllers read from a request, as the framework binds it (never their services).
/// </summary>
internal static class ActionParameters
{
    /// <summary>
    /// Lists the parameters of an endpoint's action that come from the request: the route, the query, the body, a form.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The parameters; none for an endpoint that is no action.</returns>
    public static IEnumerable<ParameterDescriptor> FromRequest(Endpoint endpoint)
        => (endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.Parameters ?? [])
            .Where(static p => p.BindingInfo?.BindingSource is { IsFromRequest: true });

    /// <summary>
    /// Lists the parameters of an endpoint's action that come from the body: JSON, a form or its files.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The parameters; none for an endpoint that is no action.</returns>
    public static IEnumerable<ParameterDescriptor> FromBody(Endpoint endpoint)
        => FromRequest(endpoint)
            .Where(static p => p.BindingInfo!.BindingSource is { } source && (source == BindingSource.Body || source == BindingSource.Form || source == BindingSource.FormFile));
}
