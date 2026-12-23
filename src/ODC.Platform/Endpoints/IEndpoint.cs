namespace ODC.Platform.Endpoints;

/// <summary>
/// The HTTP side of a slice: one address of the REST API beside the request and the handler it sends (ADR 0007). It only
/// turns the HTTP request into a command or a query and the result into an answer; the rules are the handler's. The
/// feature's group (<c>&lt;Feature&gt;/Endpoints</c>) maps it with <see cref="ApiEndpoints.MapEndpoint{TEndpoint}"/>.
/// </summary>
public interface IEndpoint
{
    /// <summary>
    /// Maps the address with what it needs beyond its group: a permission, a rate limit, the size of its request.
    /// </summary>
    /// <param name="group">The group of the feature: its prefix, its tag and the permission all its addresses need.</param>
    static abstract void Map(IEndpointRouteBuilder group);
}
