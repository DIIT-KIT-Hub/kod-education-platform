namespace ODC.Platform.Infrastructure.Gateway;

/// <summary>
/// What came of a request to the notification gateway. Whoever asked checks the body as it would check a stranger's.
/// </summary>
/// <typeparam name="TBody">The type of the body.</typeparam>
/// <param name="Status">The status of the answer; 0 when there was none or it could not be read.</param>
/// <param name="Body">The body of a 200.</param>
/// <param name="Outcome">Why there is no body, as the gateway names it.</param>
/// <param name="RetryAfter">How long the gateway asked to wait, if it did.</param>
public sealed record GatewayAnswer<TBody>(int Status, TBody? Body = null, string? Outcome = null, TimeSpan? RetryAfter = null)
    where TBody : class;
