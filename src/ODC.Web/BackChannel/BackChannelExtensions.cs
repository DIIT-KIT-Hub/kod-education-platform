namespace ODC.Web.BackChannel;

/// <summary>
/// Adds the back channel to the pipeline.
/// </summary>
internal static class BackChannelExtensions
{
    /// <summary>
    /// Answers the requests of the back channel before anything of the site's pipeline sees them.
    /// </summary>
    /// <param name="app">The web application.</param>
    /// <returns>The same application.</returns>
    public static WebApplication UseBackChannel(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        _ = app.UseMiddleware<BackChannelMiddleware>();
        return app;
    }
}
