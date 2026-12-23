using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ODC.Testing.Server;

/// <summary>
/// What the endpoints read from a request, as the framework binds it (never their services).
/// </summary>
internal static class EndpointParameters
{
    /// <summary>
    /// The objects of the request itself, which an endpoint gets whole.
    /// </summary>
    private static readonly HashSet<Type> OfTheRequest =
        [typeof(CancellationToken), typeof(HttpContext), typeof(HttpRequest), typeof(HttpResponse), typeof(ClaimsPrincipal)];

    /// <summary>
    /// Lists the parameters of an endpoint that come from the request: the route, the query, the body, a form.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <param name="services">Tells the services apart.</param>
    /// <returns>The parameters; none for an endpoint that is no handler of ours.</returns>
    public static IEnumerable<ParameterInfo> FromRequest(Endpoint endpoint, IServiceProvider services)
    {
        var registered = services.GetRequiredService<IServiceProviderIsService>();
        return (HandlerOf(endpoint)?.GetParameters() ?? [])
            .Where(p => !OfTheRequest.Contains(p.ParameterType) && !registered.IsService(p.ParameterType));
    }

    /// <summary>
    /// Whether an endpoint reads a body: JSON, a form or its files.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>True when it does.</returns>
    public static bool ReadsBody(Endpoint endpoint) => endpoint.Metadata.GetMetadata<IAcceptsMetadata>() is not null;

    /// <summary>
    /// Finds the method that answers an endpoint of a module.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The method, or null for an endpoint of the host or the framework.</returns>
    public static MethodInfo? HandlerOf(Endpoint endpoint)
        => endpoint.Metadata.GetMetadata<MethodInfo>() is { } method && ServerAssemblies.Modules.Contains(method.DeclaringType?.Assembly) ? method : null;
}
