namespace ODC.Platform.Security;

/// <summary>
/// Marks an endpoint whose answer takes as long as the person's connection needs: a file it downloads, or an exchange that has
/// a lane of its own (the signing relay). It does not count among
/// the requests one person may have under way at once (<see cref="RateLimitOptions.ApiAtOnce"/>), or a few slow downloads
/// would hold back the pages.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LongAnswerAttribute : Attribute;
