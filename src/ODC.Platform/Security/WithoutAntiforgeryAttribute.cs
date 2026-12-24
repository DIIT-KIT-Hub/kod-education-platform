namespace ODC.Platform.Security;

/// <summary>
/// Marks a state-changing endpoint that takes no antiforgery token, because the browser itself sends the request — no page
/// does, so none could add the token — and something no other site has proves it. Every such address is on a list of
/// <c>EndpointSecurityTests</c>.
/// </summary>
/// <param name="reason">What stands in for the token.</param>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class WithoutAntiforgeryAttribute(string reason) : Attribute
{
    /// <summary>
    /// Gets what stands in for the token.
    /// </summary>
    public string Reason { get; } = reason;
}
