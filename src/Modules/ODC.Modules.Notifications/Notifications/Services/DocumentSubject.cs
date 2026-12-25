namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// The subject of a notification about a document.
/// </summary>
internal static class DocumentSubject
{
    /// <summary>
    /// Names a document by its number and title, or by its title alone while it waits for its registration.
    /// </summary>
    /// <param name="number">The registration number, if it has one.</param>
    /// <param name="title">The title.</param>
    /// <returns>The subject.</returns>
    public static string Of(string? number, string title) => number is null ? title : $"{number} · {title}";
}
