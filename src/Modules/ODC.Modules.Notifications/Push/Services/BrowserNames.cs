namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// Names a browser and its system by its user agent ("Chrome, Windows"): enough for the owner to recognize the device, never
/// to decide anything, since a browser may call itself whatever it likes. The names are those of the client's list of sign-ins
/// (<c>features/profile/lib/device.ts</c>).
/// </summary>
internal static class BrowserNames
{
    /// <summary>
    /// The browsers by the mark each leaves. The order decides: almost every browser also names Chrome or Safari.
    /// </summary>
    private static readonly (string Mark, string Name)[] Browsers =
    [
        ("Edg", "Edge"),
        ("OPR/", "Opera"),
        ("Opera/", "Opera"),
        ("SamsungBrowser/", "Samsung Internet"),
        ("Firefox/", "Firefox"),
        ("FxiOS/", "Firefox"),
        ("Chrome/", "Chrome"),
        ("CriOS/", "Chrome"),
        ("Safari/", "Safari"),
    ];

    /// <summary>
    /// The systems the same way: Android also names Linux, an iPhone and an iPad also name Mac OS X.
    /// </summary>
    private static readonly (string Mark, string Name)[] Systems =
    [
        ("iPhone", "iOS"),
        ("iPad", "iPadOS"),
        ("Android", "Android"),
        ("Windows", "Windows"),
        ("CrOS", "ChromeOS"),
        ("Macintosh", "macOS"),
        ("Linux", "Linux"),
    ];

    /// <summary>
    /// Names a browser.
    /// </summary>
    /// <param name="userAgent">The user agent.</param>
    /// <returns>The names; empty when neither is known.</returns>
    public static string Of(string? userAgent)
        => string.Join(", ", new[] { Find(Browsers, userAgent), Find(Systems, userAgent) }.Where(static name => name is not null));

    /// <summary>
    /// Finds the first name whose mark the user agent carries.
    /// </summary>
    /// <param name="known">The names.</param>
    /// <param name="userAgent">The user agent.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    private static string? Find((string Mark, string Name)[] known, string? userAgent)
        => userAgent is null ? null : Array.Find(known, k => userAgent.Contains(k.Mark, StringComparison.Ordinal)).Name;
}
