using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.UnitTests.Notifications;

/// <summary>
/// Who is told that a person will be away and somebody acts for them (review R2-E02).
/// </summary>
public sealed class AbsenceNotificationTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The organizations and people.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="AbsenceNotificationTests"/> class on emptied test databases.
    /// </summary>
    /// <param name="database">The databases.</param>
    public AbsenceNotificationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_absent_person_and_the_substitute_learn_of_what_an_administrator_recorded()
    {
        await TellAsync(_world.Admin, _world.EmployeeA, _world.HrA);

        var absent = Assert.Single(await NotificationsAsync(_world.EmployeeA));
        Assert.Equal((NotificationKind.AbsenceRecorded, _world.HrA.FullName, "10.01.2027 – 12.01.2027", "/profile"), (absent.Kind, absent.Subject, absent.Preview, absent.Link));
        var substitute = Assert.Single(await NotificationsAsync(_world.HrA));
        Assert.Equal((NotificationKind.SubstituteAppointed, _world.EmployeeA.FullName), (substitute.Kind, substitute.Subject));
    }

    [Fact]
    public async Task Nobody_is_told_of_what_they_recorded_themselves()
    {
        await TellAsync(_world.EmployeeA, _world.EmployeeA, _world.HrA);

        Assert.Empty(await NotificationsAsync(_world.EmployeeA));
        Assert.Single(await NotificationsAsync(_world.HrA));
    }

    /// <summary>
    /// Delivers the news of an absence to its handler.
    /// </summary>
    /// <param name="actor">Who recorded it.</param>
    /// <param name="member">Who is away.</param>
    /// <param name="substitute">Who acts for them.</param>
    /// <returns>A task.</returns>
    private Task TellAsync(User actor, User member, User substitute)
    {
        var services = _world.As(actor);
        var handler = new AbsenceNotifications(services.Get<OrganizationDbContext>(), services.Get<INotifier>());
        var recorded = new AbsenceRecorded(Guid.CreateVersion7(), actor.Id, member.Id, substitute.Id, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 12));
        return handler.HandleAsync(recorded, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The notifications of a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>The notifications.</returns>
    private async Task<IReadOnlyList<NotificationDto>> NotificationsAsync(User person)
        => (await _world.As(person).SendAsync(new ListNotificationsQuery())).Items;
}
