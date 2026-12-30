namespace ODC.Modules.People.Users.Services;

/// <summary>
/// The words of the column «Статус» of an imported file. An empty cell says nothing of the status and any other word is a
/// mistake of the row: a slip of the pen must neither unblock an account nor leave open one that was to be blocked.
/// </summary>
internal static class UserStatusWords
{
    /// <summary>
    /// What says that the account works.
    /// </summary>
    private static readonly HashSet<string> Active = new(StringComparer.OrdinalIgnoreCase) { "активний", "активна", "активно", "active", "1", "так", "yes" };

    /// <summary>
    /// What says that the account is blocked.
    /// </summary>
    private static readonly HashSet<string> Blocked = new(StringComparer.OrdinalIgnoreCase) { "заблокований", "заблокована", "заблоковано", "blocked", "inactive", "0", "ні", "no" };

    /// <summary>
    /// Reads a cell.
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <param name="isActive">Whether the account works; <see langword="null"/> when the cell is empty.</param>
    /// <returns>Whether the cell is empty or holds a known word.</returns>
    public static bool TryRead(string? cell, out bool? isActive)
    {
        isActive = null;
        var word = cell?.Trim();
        if (string.IsNullOrEmpty(word))
        {
            return true;
        }

        if (Active.Contains(word))
        {
            isActive = true;
        }
        else if (Blocked.Contains(word))
        {
            isActive = false;
        }

        return isActive is not null;
    }
}
