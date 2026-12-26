namespace ODC.Platform.Infrastructure.Persistence.Seeding;

/// <summary>
/// A demo account with its place of work.
/// </summary>
/// <param name="Email">The address, the sign-in name.</param>
/// <param name="Last">The last name.</param>
/// <param name="First">The first name.</param>
/// <param name="Middle">The patronymic.</param>
/// <param name="Unit">The code of the unit of the main position (<see langword="null"/> — the first organization).</param>
/// <param name="Role">The code of the role of the main position.</param>
/// <param name="Title">The title of the main position.</param>
/// <param name="TaxNumber">A made-up taxpayer number with a valid check digit.</param>
internal sealed record DemoPerson(string Email, string Last, string First, string Middle, string? Unit, string Role, string Title, string TaxNumber)
{
    /// <summary>
    /// Gets the other positions: the unit's code, the role's code and the title. One in the organization of the main
    /// position is a second position there, one in another organization makes the person work in both.
    /// </summary>
    public IReadOnlyList<(string Unit, string Role, string Title)> Also { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the account gets no password: it awaits activation, like an invited person.
    /// </summary>
    public bool AwaitsActivation { get; init; }

    /// <summary>
    /// Gets a value indicating whether the account is blocked.
    /// </summary>
    public bool IsBlocked { get; init; }
}
