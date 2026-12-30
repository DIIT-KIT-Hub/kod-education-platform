namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// A cell of a value an account may lack: an empty one keeps what the account has, a dash erases it.
/// </summary>
/// <param name="Text">The typed text, or <see langword="null"/>.</param>
/// <param name="IsErased">Whether a dash was typed.</param>
internal readonly record struct OptionalCell(string? Text, bool IsErased)
{
    /// <summary>
    /// Reads a cell.
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <returns>What it says.</returns>
    public static OptionalCell Of(string? cell) => cell?.Trim() switch
    {
        null or "" => default,
        "-" or "–" or "—" => new OptionalCell(null, IsErased: true),
        var text => new OptionalCell(text, IsErased: false),
    };

    /// <summary>
    /// The value after the import.
    /// </summary>
    /// <param name="stored">The value the account has.</param>
    /// <returns>The value.</returns>
    public string? Over(string? stored) => IsErased ? null : Text ?? stored;
}
