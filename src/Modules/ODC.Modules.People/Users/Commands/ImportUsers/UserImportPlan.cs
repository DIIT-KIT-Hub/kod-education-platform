using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// A validated import group for a single e-mail.
/// </summary>
/// <param name="Row">The first row number.</param>
/// <param name="Email">The normalized e-mail.</param>
/// <param name="LastName">The last name.</param>
/// <param name="FirstName">The first name.</param>
/// <param name="MiddleName">The patronymic.</param>
/// <param name="PhoneNumber">The phone.</param>
/// <param name="Positions">The valid positions, with the titles as typed.</param>
/// <param name="HasPositionRows">Whether the file has any position rows for the e-mail.</param>
/// <param name="IsActive">The account state, or <see langword="null"/> when the file says nothing of it: an existing account keeps
/// its own, a new one works.</param>
/// <param name="TaxNumber">The taxpayer number to set (normalized), or <see langword="null"/> to keep the stored one.</param>
internal sealed record UserImportPlan(
    int Row,
    string Email,
    string LastName,
    string FirstName,
    OptionalCell MiddleName,
    OptionalCell PhoneNumber,
    List<PositionInputDto> Positions,
    bool HasPositionRows,
    bool? IsActive,
    string? TaxNumber)
{
    /// <summary>
    /// Writes the personal data into an account, by the rules of the domain.
    /// </summary>
    /// <param name="user">The account.</param>
    public void WriteTo(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.UpdatePersonalData(LastName, FirstName, MiddleName.Over(user.MiddleName), PhoneNumber.Over(user.PhoneNumber));
        if (TaxNumber is not null)
        {
            user.SetTaxNumber(TaxNumber);
        }
    }

    /// <summary>
    /// Makes the account of a new person.
    /// </summary>
    /// <returns>The account.</returns>
    public User Create()
    {
        var user = new User(Email, LastName, FirstName, middleName: null);
        WriteTo(user);
        user.SetActive(IsActive ?? true);
        return user;
    }

    /// <summary>
    /// Whether the account has the personal data of the file already. The number is not compared: whether it is the same is told
    /// only to whoever may see it.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>Whether nothing of it would change.</returns>
    public bool MatchesPerson(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var after = new User(Email, user.LastName, user.FirstName, user.MiddleName);
        after.UpdatePersonalData(LastName, FirstName, MiddleName.Over(user.MiddleName), PhoneNumber.Over(user.PhoneNumber));
        return after.LastName == user.LastName
            && after.FirstName == user.FirstName
            && after.MiddleName == user.MiddleName
            && after.PhoneNumber == user.PhoneNumber
            && (IsActive is null || IsActive == user.IsActive);
    }

    /// <summary>
    /// The positions of the file over those the person has: an empty title keeps the one of the same role in the same unit.
    /// </summary>
    /// <param name="held">The positions the person has.</param>
    /// <returns>The plan with the titles as they will be.</returns>
    public UserImportPlan Over(IReadOnlyCollection<StaffPosition> held)
        => this with
        {
            Positions =
            [
                .. Positions.DistinctBy(static p => (p.UnitId, p.RoleId)).Select(p => p with
                {
                    Title = OptionalCell.Of(p.Title).Over(held.FirstOrDefault(h => h.OrganizationUnitId == p.UnitId && h.RoleId == p.RoleId)?.Title),
                }),
            ],
        };

    /// <summary>
    /// Whether the person holds exactly the positions of the file; a file without any keeps them.
    /// </summary>
    /// <param name="held">The positions the person has.</param>
    /// <returns>Whether none would change.</returns>
    public bool MatchesPositions(IReadOnlyCollection<StaffPosition> held)
        => Positions.Count == 0
            || (Positions.Count == held.Count
                && Positions.TrueForAll(p => held.Any(h => h.OrganizationUnitId == p.UnitId && h.RoleId == p.RoleId && h.IsPrimary == p.IsPrimary && h.Title == p.Title)));
}
