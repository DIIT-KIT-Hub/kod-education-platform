namespace ODC.Web.Hosting;

/// <summary>
/// Why the host is built, for the checks of the settings. An operator's command answers no request and issues no token, so
/// it is not held to what only a serving process needs; whatever is configured and broken is still refused.
/// </summary>
/// <param name="IsCommand">Whether an operator's command runs instead of the cabinet.</param>
internal sealed record StartPurpose(bool IsCommand);
