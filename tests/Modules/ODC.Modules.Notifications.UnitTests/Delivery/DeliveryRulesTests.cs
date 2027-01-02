using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Notifications.UnitTests.Delivery;

/// <summary>
/// The rules of the delivery without a database: the categories, the defaults and what a digest lists.
/// </summary>
public sealed class DeliveryRulesTests
{
    [Fact]
    public void Every_kind_of_notification_has_a_decided_category()
        => Assert.Empty(Enum.GetValues<NotificationKind>().Except(NotificationCategories.DecidedKinds));

    [Theory]
    [InlineData("DocumentToApprove", NotificationCategory.DocumentsAction)]
    [InlineData("DocumentToAcknowledge", NotificationCategory.DocumentsAction)]
    [InlineData("DocumentCommented", NotificationCategory.DocumentsProgress)]
    [InlineData("ChatMention", NotificationCategory.Chats)]
    [InlineData("NewsPublished", NotificationCategory.News)]
    [InlineData("TicketClosed", NotificationCategory.Requests)]
    [InlineData("ExportExpired", NotificationCategory.Exchange)]
    [InlineData("ImportExpired", NotificationCategory.Exchange)]
    [InlineData("DealArchived", NotificationCategory.Deals)]
    [InlineData("SomethingElse", NotificationCategory.DocumentsProgress)]
    public void A_kind_nobody_decided_yet_falls_into_a_category_by_its_name(string name, NotificationCategory expected)
        => Assert.Equal(expected, NotificationCategories.ByName(name));

    [Theory]
    [InlineData(NotificationCategory.DocumentsAction, DeliveryMode.Immediately)]
    [InlineData(NotificationCategory.DocumentsProgress, DeliveryMode.Digest)]
    [InlineData(NotificationCategory.Requests, DeliveryMode.Immediately)]
    [InlineData(NotificationCategory.Exchange, DeliveryMode.Immediately)]
    [InlineData(NotificationCategory.Chats, DeliveryMode.Off)]
    [InlineData(NotificationCategory.News, DeliveryMode.Off)]
    [InlineData(NotificationCategory.Deals, DeliveryMode.Off)]
    public void An_account_without_settings_has_the_defaults(NotificationCategory category, DeliveryMode expected)
    {
        Assert.Equal(expected, DeliveryPreferences.Default.ModeOf(NotificationChannel.Email, category));
        Assert.Equal(DeliveryMode.Off, (DeliveryPreferences.Default with { EmailEnabled = false }).ModeOf(NotificationChannel.Email, category));
    }

    [Fact]
    public void The_hour_of_the_digest_is_an_hour_of_the_day()
    {
        var settings = new NotificationSettings(Guid.NewGuid());
        Assert.Equal((true, 9), (settings.EmailEnabled, settings.DigestHour));

        settings.Set(false, 23);
        Assert.Equal((false, 23), (settings.EmailEnabled, settings.DigestHour));

        Assert.Throws<DomainException>(() => settings.Set(true, 24));
        Assert.Throws<DomainException>(() => settings.Set(true, -1));
    }

    [Theory]
    [InlineData(NotificationKind.ContractExpiring, "2027-01-31", "Договір діє до 31 січня 2027")]
    [InlineData(NotificationKind.ContractNoticeDeadline, "2027-01-31", "Договір продовжиться автоматично, якщо не повідомити про непродовження до 31 січня 2027")]
    [InlineData(NotificationKind.ContractNoticeDeadline, "2026-12-30+disagreements", "Строк повідомити про непродовження договору минув 30 грудня 2026")]
    public void An_e_mail_about_a_contract_names_its_day_and_whether_it_passed(NotificationKind kind, string code, string expected)
        => Assert.Equal(expected, NotificationTitles.Of(new DeliverableNotification(Guid.NewGuid(), kind, Guid.NewGuid(), "12-К", "/", 1, DateTimeOffset.UtcNow, null!, code), new DateOnly(2026, 12, 31)));

    [Fact]
    public void A_digest_lists_its_own_categories_and_the_immediate_e_mails_that_were_put_off()
    {
        Assert.True(NotificationDigests.Lists(DeliveryMode.Digest, null));
        Assert.True(NotificationDigests.Lists(DeliveryMode.Digest, DeliveryState.Deferred));
        Assert.False(NotificationDigests.Lists(DeliveryMode.Digest, DeliveryState.Sent));
        Assert.True(NotificationDigests.Lists(DeliveryMode.Immediately, DeliveryState.Deferred));
        Assert.False(NotificationDigests.Lists(DeliveryMode.Immediately, DeliveryState.Waiting));
        Assert.False(NotificationDigests.Lists(DeliveryMode.Immediately, null));
        Assert.False(NotificationDigests.Lists(DeliveryMode.Off, DeliveryState.Deferred));
    }
}
