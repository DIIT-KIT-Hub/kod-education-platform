using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.UnitTests.Infrastructure.Persistence;

/// <summary>
/// The demo people and units (<c>Seed:DemoData</c>): the basic volume stays what the tests rely on, and the full one
/// can be created — every unit has its parent before it, every person a place, an address and a number of their own.
/// </summary>
public sealed class DemoPopulationTests
{
    [Fact]
    public void The_basic_volume_is_the_one_the_tests_know()
    {
        var units = DemoPopulation.UnitsOf(DemoVolume.Basic);
        var staff = DemoPopulation.StaffOf(DemoVolume.Basic);

        Assert.Equal(17, units.Count);
        Assert.Equal(14, staff.Count);
        Assert.Equal(["FUND"], units.Where(static u => u.Parent is { Length: 0 }).Select(static u => u.Code));
        Assert.Equal("director@odc.local", staff[0].Email);
        Assert.Equal("1234567899", staff[0].TaxNumber);
        Assert.DoesNotContain(staff, static p => p.AwaitsActivation || p.IsBlocked || p.Role == SystemRoles.Administrator);
    }

    [Fact]
    public void The_full_volume_begins_with_the_basic_one()
    {
        var basic = DemoPopulation.StaffOf(DemoVolume.Basic);
        var full = DemoPopulation.StaffOf(DemoVolume.Full);

        Assert.Equal(basic, full.Take(basic.Count));
        Assert.Equal(DemoPopulation.UnitsOf(DemoVolume.Basic), DemoPopulation.UnitsOf(DemoVolume.Full).Take(DemoPopulation.UnitsOf(DemoVolume.Basic).Count));
        Assert.True(full.Count > 100, $"{full.Count} people");
        Assert.Equal(["FUND", "NORD"], DemoPopulation.UnitsOf(DemoVolume.Full).Where(static u => u.Parent is { Length: 0 }).Select(static u => u.Code));
    }

    [Fact]
    public void Every_unit_of_the_full_volume_comes_after_its_parent()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, _, _, _, parent) in DemoPopulation.UnitsOf(DemoVolume.Full))
        {
            Assert.True(string.IsNullOrEmpty(parent) || seen.Contains(parent), $"{code} comes before its parent {parent}");
            Assert.True(seen.Add(code), $"{code} is there twice");
        }
    }

    [Fact]
    public void Every_person_of_the_full_volume_has_a_place_an_address_and_a_number_of_their_own()
    {
        var units = DemoPopulation.UnitsOf(DemoVolume.Full).Select(static u => u.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var staff = DemoPopulation.StaffOf(DemoVolume.Full);

        Assert.Equal(staff.Count, staff.Select(static p => p.Email).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(staff.Count, staff.Select(static p => p.TaxNumber).Distinct().Count());
        Assert.All(staff, person =>
        {
            Assert.EndsWith("@odc.local", person.Email, StringComparison.Ordinal);
            Assert.Equal(person.Email, EmailAddress.Normalize(person.Email));
            Assert.True(TaxNumber.IsValid(person.TaxNumber), person.TaxNumber);
            Assert.True(person.Unit is null || units.Contains(person.Unit), person.Unit);
            Assert.All(person.Also, other => Assert.Contains(other.Unit, units));
            Assert.Contains(person.Role, SystemRoles.All.Select(static r => r.Code));
        });
    }

    [Fact]
    public void The_full_volume_has_every_role_and_the_accounts_an_administrator_meets()
    {
        var staff = DemoPopulation.StaffOf(DemoVolume.Full);

        Assert.Equal(SystemRoles.All.Select(static r => r.Code).Order(), staff.Select(static p => p.Role).Distinct().Order());
        Assert.Single(staff, static p => p.Email == DemoPopulation.AdministratorEmail && p.Role == SystemRoles.Administrator && p.Unit is null);
        Assert.Contains(staff, static p => p.AwaitsActivation);
        Assert.Contains(staff, static p => p.IsBlocked);
        Assert.Contains(staff, static p => p.Also.Count > 0);
    }

    [Fact]
    public void The_people_are_the_same_on_every_start()
    {
        Assert.Equal(DemoPopulation.StaffOf(DemoVolume.Full), DemoPopulation.StaffOf(DemoVolume.Full));
    }
}
