using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Commands.UpdateColors;
using ODC.Modules.Identity.Profile.Domain;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Modules.Identity.Profile.Persistence;
using ODC.Modules.Identity.Profile.Queries.GetColors;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.UnitTests.Profile;

/// <summary>
/// The colours a person chooses for the interface: one palette per theme, kept in the master database with the account.
/// </summary>
public sealed class InterfaceColorsTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// A palette of the light theme.
    /// </summary>
    private static readonly PaletteDto Light = new("#1f6feb", "#eef4ff", "#ffffff", "#0b1f3a");

    /// <summary>
    /// A palette of the dark theme.
    /// </summary>
    private static readonly PaletteDto Dark = new("#6cb2ff", "#0b1220", "#111a2c", "#eaf2ff");

    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// Initializes a new instance of the <see cref="InterfaceColorsTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class (emptied for every test).</param>
    public InterfaceColorsTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task Nobody_has_colours_of_their_own_at_first()
        => Assert.Equal(new InterfaceColorsDto(null, null), (await _world.As(_world.EmployeeA).SendAsync(new GetColorsQuery())).Ok());

    [Fact]
    public async Task The_colours_of_both_themes_are_kept_for_their_owner_alone()
    {
        Assert.True((await _world.As(_world.EmployeeA).SendAsync(new UpdateColorsCommand(new InterfaceColorsDto(Light, Dark)))).IsSuccess);

        Assert.Equal(new InterfaceColorsDto(Light, Dark), (await _world.As(_world.EmployeeA).SendAsync(new GetColorsQuery())).Ok());
        Assert.Equal(new InterfaceColorsDto(null, null), (await _world.As(_world.HrA).SendAsync(new GetColorsQuery())).Ok());
        Assert.All(Stored(), palette => Assert.Equal(_world.EmployeeA.Id, palette.UserId));
    }

    [Fact]
    public async Task A_new_palette_replaces_the_old_one_and_a_theme_without_one_goes_back_to_the_cabinets()
    {
        var employee = _world.As(_world.EmployeeA);
        Assert.True((await employee.SendAsync(new UpdateColorsCommand(new InterfaceColorsDto(Light, Dark)))).IsSuccess);

        var changed = Light with { Accent = "#AA3366" };
        Assert.True((await _world.As(_world.EmployeeA).SendAsync(new UpdateColorsCommand(new InterfaceColorsDto(changed, null)))).IsSuccess);

        var palette = Assert.Single(Stored());
        Assert.Equal((ColorTheme.Light, "#aa3366", Light.Background), (palette.Theme, palette.Accent, palette.Background));

        Assert.True((await _world.As(_world.EmployeeA).SendAsync(new UpdateColorsCommand(new InterfaceColorsDto(null, null)))).IsSuccess);
        Assert.Empty(Stored());
    }

    [Theory]
    [InlineData("")]
    [InlineData("red")]
    [InlineData("#fff")]
    [InlineData("1f6feb0")]
    [InlineData("#1f6fe")]
    [InlineData("#1f6feb0")]
    [InlineData("#1f6feg")]
    [InlineData("#１f6feb")]
    [InlineData("url(#a)")]
    public async Task Only_a_colour_of_six_hexadecimal_digits_is_kept(string color)
    {
        Assert.True((await _world.As(_world.EmployeeA).SendAsync(new UpdateColorsCommand(new InterfaceColorsDto(Light, null)))).IsSuccess);

        PaletteDto[] refused = [Light with { Accent = color }, Light with { Background = color }, Light with { Surface = color }, Light with { Text = color }];
        foreach (var palette in refused)
        {
            var result = await _world.As(_world.EmployeeA).SendAsync(new UpdateColorsCommand(new InterfaceColorsDto(palette, Dark)));

            Assert.Equal(ErrorType.Validation, result.Failure());
        }

        // A refusal leaves both themes as they were.
        Assert.Equal(new InterfaceColorsDto(Light, null), (await _world.As(_world.EmployeeA).SendAsync(new GetColorsQuery())).Ok());
    }

    [Fact]
    public async Task The_colours_go_with_the_account()
    {
        Assert.True((await _world.As(_world.EmployeeA).SendAsync(new UpdateColorsCommand(new InterfaceColorsDto(Light, Dark)))).IsSuccess);

        await using var master = new MasterDbContext(_database.MasterOptions);
        await master.Users.Where(u => u.Id == _world.EmployeeA.Id).ExecuteDeleteAsync(TestContext.Current.CancellationToken);

        Assert.Empty(Stored());
    }

    /// <summary>
    /// Reads the stored palettes past every change tracker.
    /// </summary>
    /// <returns>The palettes.</returns>
    private List<UserPalette> Stored()
    {
        using var master = new MasterDbContext(_database.MasterOptions);
        return [.. master.UserPalettes.AsNoTracking()];
    }
}
