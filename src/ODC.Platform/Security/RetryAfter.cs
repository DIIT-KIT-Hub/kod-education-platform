using System.Globalization;

namespace ODC.Platform.Security;

/// <summary>
/// The header <c>Retry-After</c> of a refusal that ends by itself — 429 and 503 — in seconds (RFC 9110 §10.2.3; audit
/// RATE-11): the client waits that long instead of asking at once again. An answer built as problem details carries its time
/// in the member <see cref="Member"/>, which the host moves into the header (<see cref="Apply"/>).
/// </summary>
public static class RetryAfter
{
    /// <summary>
    /// The member of the problem details that carries the time to the header; it does not reach the client.
    /// </summary>
    public const string Member = "retryAfter";

    /// <summary>
    /// The time of a refusal that knows none of its own: a busy server or a full queue is free again soon.
    /// </summary>
    public static readonly TimeSpan Default = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Writes the header of an answer that is about to be sent.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="after">The time, at least a second.</param>
    public static void Write(HttpResponse response, TimeSpan after)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers.RetryAfter = Math.Max(1L, (long)Math.Ceiling(after.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Writes the header of a problem answer: the time its details carry, else <see cref="Default"/> for 429 and 503.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="status">The status of the problem.</param>
    /// <param name="members">The members of the problem details.</param>
    public static void Apply(HttpResponse response, int? status, IDictionary<string, object?> members)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(members);
        var known = members.Remove(Member, out var value) && value is TimeSpan time ? time : (TimeSpan?)null;
        if (response.Headers.RetryAfter.Count == 0
            && (known is not null || status is StatusCodes.Status429TooManyRequests or StatusCodes.Status503ServiceUnavailable))
        {
            Write(response, known ?? Default);
        }
    }
}
