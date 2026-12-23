namespace ODC.Platform.Security;

/// <summary>
/// Has the browser forget what it kept of the cabinet once a sign-in is over (audit WEB-08, review JWT-N3): the cached photos
/// and files, and the storage of the pages, which holds only the theme, the colours and the last page. Never the cookies:
/// those left keep the language and the known device, and the token cookies are removed by name.
/// </summary>
public static class ClearSiteData
{
    /// <summary>
    /// The name of the header.
    /// </summary>
    public const string Header = "Clear-Site-Data";

    /// <summary>
    /// What the browser forgets.
    /// </summary>
    public const string Value = "\"cache\", \"storage\"";

    /// <summary>
    /// Writes the header of an answer that is about to be sent.
    /// </summary>
    /// <param name="response">The answer.</param>
    public static void Write(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers[Header] = Value;
    }
}
