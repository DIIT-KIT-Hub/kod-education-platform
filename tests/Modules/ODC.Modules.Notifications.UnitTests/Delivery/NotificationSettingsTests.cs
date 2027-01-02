using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Commands.Unsubscribe;
using ODC.Modules.Notifications.Delivery.Commands.UpdateNotificationSettings;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Delivery.Queries.GetNotificationSettings;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Modules.Notifications.Telegram.Domain;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.UnitTests.Delivery;

/// <summary>
/// The settings of a person, the links that unsubscribe without a sign-in, and what is left of an erased account.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class NotificationSettingsTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// A channel the server cannot use and nobody connected, with its defaults: what asks something of the person.
    /// </summary>
    private static readonly ChannelSettingsDto Untouched = new(false, false, true, false, false, false, true, true, false);

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_settings_are_the_defaults_until_the_person_changes_them()
    {
        using var cabinet = new DeliveryCabinet(database);
        var defaults = (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok();
        Assert.Equal(
            new NotificationSettingsDto(true, 9, DeliveryMode.Immediately, DeliveryMode.Digest, DeliveryMode.Off, DeliveryMode.Off, DeliveryMode.Immediately, DeliveryMode.Immediately, DeliveryMode.Off, true, true, Untouched, Untouched, 0),
            defaults);

        var wanted = new NotificationSettingsRequestDto(true, 18, DeliveryMode.Digest, DeliveryMode.Off, DeliveryMode.Immediately, DeliveryMode.Digest, DeliveryMode.Immediately, DeliveryMode.Immediately, DeliveryMode.Off, 0);
        Assert.True((await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(wanted))).IsSuccess);

        var saved = (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok();
        Assert.Equal(
            new NotificationSettingsDto(true, 18, DeliveryMode.Digest, DeliveryMode.Off, DeliveryMode.Immediately, DeliveryMode.Digest, DeliveryMode.Immediately, DeliveryMode.Immediately, DeliveryMode.Off, true, true, Untouched, Untouched, 1),
            saved);
        var entry = Assert.Single(cabinet.Audit.Entries);
        Assert.Equal((AuditActions.NotificationSettingsChanged, cabinet.Person.Id.ToString()), (entry.Action, entry.EntityId));

        // The same choice again (an answer that was lost, with the revision of before) changes nothing, so nothing is recorded.
        Assert.True((await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(wanted))).IsSuccess);
        Assert.Single(cabinet.Audit.Entries);
        Assert.Equal(1, (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok().Revision);
    }

    [Fact]
    public async Task A_choice_made_on_former_settings_is_refused_and_changes_nothing()
    {
        using var cabinet = new DeliveryCabinet(database);
        var shown = new NotificationSettingsRequestDto(true, 9, DeliveryMode.Immediately, DeliveryMode.Digest, DeliveryMode.Off, DeliveryMode.Off, DeliveryMode.Immediately, DeliveryMode.Immediately, DeliveryMode.Off, 0);
        var push = new ChannelCategoriesRequestDto(true, false, true, false, true, true, false);

        // One tab changes a channel, which touches no field of the e-mails; the other one still shows the settings of before.
        Assert.True((await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(shown with { Push = push }))).IsSuccess);
        var late = await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(shown with { DigestHour = 18 }));

        Assert.Equal((ErrorType.Conflict, "concurrency"), (late.Error!.Type, late.Error.Code));
        var current = (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok();
        Assert.Equal((9, true, 1), (current.DigestHour, current.Push.Chats, current.Revision));
        Assert.Single(cabinet.Audit.Entries);

        // Chosen again on what is there now, it is saved and leaves the channel alone.
        Assert.True((await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(shown with { DigestHour = 18, Revision = current.Revision }))).IsSuccess);
        current = (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok();
        Assert.Equal((18, true, 2), (current.DigestHour, current.Push.Chats, current.Revision));
    }

    [Fact]
    public async Task Of_two_first_choices_made_at_once_one_is_refused()
    {
        using var cabinet = new DeliveryCabinet(database);

        // Two requests are two units of work: each has a context of its own, as on a server. Different categories, so
        // nothing but the revision makes them meet.
        await using var first = new MasterDbContext(database.MasterOptions);
        await using var second = new MasterDbContext(database.MasterOptions);
        Task<PreferenceChange> ChooseAsync(MasterDbContext master, NotificationCategory category)
            => new DeliveryPreferenceStore(master).ChangeAsync(
                cabinet.Person.Id,
                current => current with { Email = new Dictionary<NotificationCategory, DeliveryMode>(current.Email) { [category] = DeliveryMode.Digest } },
                static () => { },
                shownRevision: 0,
                TestContext.Current.CancellationToken);

        var outcomes = await Task.WhenAll(ChooseAsync(first, NotificationCategory.Chats), ChooseAsync(second, NotificationCategory.News));

        Assert.Single(outcomes, PreferenceChange.Saved);
        Assert.Single(outcomes, PreferenceChange.Outdated);
        var current = (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok();
        Assert.Equal(1, current.Revision);
        Assert.Single(new[] { current.Chats, current.News }, DeliveryMode.Digest);
    }

    [Fact]
    public async Task What_the_browsers_and_telegram_tell_of_is_chosen_apart_and_stays_when_left_out()
    {
        using var cabinet = new DeliveryCabinet(database);
        var emails = new NotificationSettingsRequestDto(true, 9, DeliveryMode.Immediately, DeliveryMode.Digest, DeliveryMode.Off, DeliveryMode.Off, DeliveryMode.Immediately, DeliveryMode.Immediately, DeliveryMode.Off, 0);
        var push = new ChannelCategoriesRequestDto(false, true, true, false, false, true, false);
        Assert.True((await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(emails with { Push = push }))).IsSuccess);
        Assert.Single(cabinet.Audit.Entries);

        // The form of the e-mails alone leaves the browsers as they were chosen.
        Assert.True((await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(emails with { Chats = DeliveryMode.Digest, Revision = 1 }))).IsSuccess);

        var saved = (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok();
        Assert.Equal(new ChannelSettingsDto(false, false, false, true, true, false, false, true, false), saved.Push);
        Assert.Equal(Untouched, saved.Telegram);
        Assert.Equal((DeliveryMode.Digest, DeliveryMode.Immediately), (saved.Chats, saved.DocumentsAction));
    }

    [Fact]
    public async Task A_link_stops_the_e_mails_of_its_category_or_all_of_them()
    {
        using var cabinet = new DeliveryCabinet(database);
        var tokens = Tokens(cabinet);

        var one = (await cabinet.Services().SendAsync(new UnsubscribeCommand(tokens.Create(new UnsubscribeTarget(cabinet.Person.Id, NotificationCategory.Requests))))).Ok();
        Assert.Equal(NotificationCategory.Requests, one.Category);
        var settings = (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok();
        Assert.Equal((true, DeliveryMode.Off, DeliveryMode.Immediately), (settings.EmailEnabled, settings.Requests, settings.DocumentsAction));

        var all = tokens.Create(new UnsubscribeTarget(cabinet.Person.Id, null));
        Assert.Null((await cabinet.Services().SendAsync(new UnsubscribeCommand(all))).Ok().Category);
        Assert.False((await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok().EmailEnabled);

        // Mail programs may post it again.
        Assert.True((await cabinet.Services().SendAsync(new UnsubscribeCommand(all))).IsSuccess);
        Assert.Equal([AuditActions.NotificationsUnsubscribed, AuditActions.NotificationsUnsubscribed], cabinet.Audit.Entries.Select(static e => e.Action));
        Assert.All(cabinet.Audit.Entries, e => Assert.Equal(cabinet.Person.Id.ToString(), e.EntityId));

        // A link names no revision and works whatever it is, yet a page opened before it does not bring the e-mails back.
        Assert.Equal(2, (await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok().Revision);
        var opened = new NotificationSettingsRequestDto(true, 9, DeliveryMode.Immediately, DeliveryMode.Digest, DeliveryMode.Digest, DeliveryMode.Off, DeliveryMode.Immediately, DeliveryMode.Immediately, DeliveryMode.Off, 0);
        Assert.Equal("concurrency", (await cabinet.Services().SendAsync(new UpdateNotificationSettingsCommand(opened))).Error?.Code);
        Assert.False((await cabinet.Services().SendAsync(new GetNotificationSettingsQuery())).Ok().EmailEnabled);
    }

    [Fact]
    public async Task A_link_of_an_account_that_is_gone_answers_like_any_other()
    {
        using var cabinet = new DeliveryCabinet(database);
        var token = Tokens(cabinet).Create(new UnsubscribeTarget(Guid.NewGuid(), NotificationCategory.Chats));

        Assert.Equal(NotificationCategory.Chats, (await cabinet.Services().SendAsync(new UnsubscribeCommand(token))).Ok().Category);

        Assert.Empty(cabinet.Audit.Entries);
        Assert.False(await cabinet.World.Master.NotificationPreferences.AnyAsync(Token));
    }

    [Fact]
    public async Task A_link_that_is_forged_expired_or_made_for_something_else_is_refused()
    {
        using var cabinet = new DeliveryCabinet(database);
        var tokens = Tokens(cabinet);
        var valid = tokens.Create(new UnsubscribeTarget(cabinet.Person.Id, null));
        Assert.NotNull(tokens.Read(valid));
        Assert.True(valid.Length <= UnsubscribeTokens.MaxLength);

        var payload = cabinet.Keys.CreateProtector(UnsubscribeTokens.Purpose).Unprotect(WebEncoders.Base64UrlDecode(valid));
        var otherPurpose = WebEncoders.Base64UrlEncode(cabinet.Keys.CreateProtector("ODC.Identity.EmailConfirmation.v1").Protect(payload));
        var otherKeys = new UnsubscribeTokens(new EphemeralDataProtectionProvider(), cabinet.Clock).Create(new UnsubscribeTarget(cabinet.Person.Id, null));
        var changed = (valid[0] == 'A' ? 'B' : 'A') + valid[1..];
        string?[] refused = [null, string.Empty, "not a token", new string('A', UnsubscribeTokens.MaxLength + 1), otherPurpose, otherKeys, changed];
        foreach (var token in refused)
        {
            var answer = await cabinet.Services().SendAsync(new UnsubscribeCommand(token));
            Assert.Equal(UnsubscribeHandler.InvalidCode, answer.Error?.Code);
        }

        cabinet.Clock.Advance(UnsubscribeTokens.Lifetime);
        Assert.NotNull(tokens.Read(valid));
        cabinet.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(tokens.Read(valid));
        Assert.Empty(cabinet.Audit.Entries);
    }

    [Fact]
    public async Task An_erased_account_leaves_no_settings()
    {
        using var cabinet = new DeliveryCabinet(database);
        await cabinet.ChooseAsync(NotificationCategory.Chats, DeliveryMode.Digest);
        var master = cabinet.World.Master;
        master.Add(new NotificationDigest(cabinet.Person.Id));
        master.Add(new SentNotificationEmail(Guid.NewGuid(), cabinet.Person.Id, Guid.NewGuid(), cabinet.Clock.GetUtcNow()));
        master.Add(new SentChannelMessage(Guid.NewGuid(), cabinet.Person.Id, NotificationChannel.Push, Guid.NewGuid(), cabinet.Clock.GetUtcNow()));
        master.Add(new PushSubscription(cabinet.Person.Id, "https://push.example.com/1", "key", "secret", "Firefox, Linux", cabinet.Clock.GetUtcNow()));
        master.Add(new TelegramLink(cabinet.Person.Id, 42, cabinet.Clock.GetUtcNow()));
        master.Add(new TelegramLinkCode(cabinet.Person.Id, "hash", "stamp", cabinet.Clock.GetUtcNow()));
        await master.SaveChangesAsync(Token);

        await new DeliveryTraces(master).ForgetAsync(cabinet.Person.Id, Token);
        await master.SaveChangesAsync(Token);

        Assert.False(await master.NotificationSettings.AnyAsync(Token));
        Assert.False(await master.NotificationPreferences.AnyAsync(Token));
        Assert.False(await master.NotificationDigests.AnyAsync(Token));
        Assert.False(await master.SentNotificationEmails.AnyAsync(Token));
        Assert.False(await master.SentChannelMessages.AnyAsync(Token));
        Assert.False(await master.PushSubscriptions.AnyAsync(Token));
        Assert.False(await master.TelegramLinks.AnyAsync(Token));
        Assert.False(await master.TelegramLinkCodes.AnyAsync(Token));
    }

    /// <summary>
    /// The tokens of the cabinet's links.
    /// </summary>
    /// <param name="cabinet">The cabinet.</param>
    /// <returns>The tokens.</returns>
    private static UnsubscribeTokens Tokens(DeliveryCabinet cabinet) => new(cabinet.Keys, cabinet.Clock);
}
