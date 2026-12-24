using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Queries.GetNotification;
using ODC.Modules.Notifications.UnitTests.Delivery;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.UnitTests.Notifications;

/// <summary>
/// One notification by its identifier: what the button of a message outside the cabinet opens.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class NotificationByIdTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Its_recipient_finds_it_with_its_organization_and_nobody_else_does()
    {
        using var cabinet = new DeliveryCabinet(database);
        var notification = cabinet.Add(NotificationKind.DocumentToSign);

        var found = (await cabinet.Services().SendAsync(new GetNotificationQuery(notification.Id))).Ok();
        Assert.Equal((notification.Id, "/documents/5", cabinet.World.A.Code), (found.Id, found.Link, found.OrganizationCode));

        Assert.Equal(ErrorType.NotFound, (await cabinet.Services(cabinet.World.HrA).SendAsync(new GetNotificationQuery(notification.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await cabinet.Services().SendAsync(new GetNotificationQuery(Guid.NewGuid()))).Failure());
    }
}
