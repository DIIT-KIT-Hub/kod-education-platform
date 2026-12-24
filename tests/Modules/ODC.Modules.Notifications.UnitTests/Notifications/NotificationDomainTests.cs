using ODC.Modules.Notifications.Notifications.Domain;

namespace ODC.Modules.Notifications.UnitTests.Notifications;

/// <summary>
/// The rules of a notification without a database: its texts, its repetitions and reading.
/// </summary>
public sealed class NotificationDomainTests
{
    /// <summary>
    /// The moment of the notification.
    /// </summary>
    private static readonly DateTimeOffset Moment = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Texts_are_trimmed_and_cut_to_their_length_with_an_ellipsis()
    {
        var notification = Make(new string('а', Notification.SubjectMaxLength + 20), "  коротко  ", "   ");

        Assert.Equal(Notification.SubjectMaxLength, notification.Subject.Length);
        Assert.EndsWith("…", notification.Subject, StringComparison.Ordinal);
        Assert.Equal("коротко", notification.Preview);
        Assert.Null(notification.Code);
        Assert.Equal((1, Moment, (DateTimeOffset?)null), (notification.Count, notification.CreatedAt, notification.ReadAt));
    }

    [Fact]
    public void A_text_cut_at_a_space_does_not_end_with_the_space()
    {
        var subject = new string('а', Notification.SubjectMaxLength - 2) + " бвг";

        Assert.Equal(new string('а', Notification.SubjectMaxLength - 2) + "…", Make(subject, null, null).Subject);
    }

    [Fact]
    public void A_blank_subject_is_empty_and_a_link_is_required_within_its_length()
    {
        Assert.Equal(string.Empty, Make("  ", null, null).Subject);
        Assert.Throws<ArgumentException>(() => new Notification(Guid.CreateVersion7(), NotificationKind.NewsReply, null, Guid.CreateVersion7(), "Тема", null, null, string.Empty, Moment));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Notification(Guid.CreateVersion7(), NotificationKind.NewsReply, null, Guid.CreateVersion7(), "Тема", null, null, "/" + new string('x', Notification.LinkMaxLength), Moment));
    }

    [Fact]
    public void A_repetition_counts_and_takes_the_newest_actor_texts_and_time()
    {
        var notification = Make("Перше", "раз", null);
        var actor = Guid.CreateVersion7();

        notification.Repeat(actor, "Друге", " ", Moment.AddMinutes(5));

        Assert.Equal((2, (Guid?)actor, "Друге", (string?)null, Moment.AddMinutes(5)), (notification.Count, notification.ActorId, notification.Subject, notification.Preview, notification.CreatedAt));
    }

    [Fact]
    public void A_repetition_keeps_the_address_unless_it_names_a_new_one()
    {
        var notification = Make("Тема", null, null);
        var first = notification.Link;

        notification.Repeat(null, "Тема", null, Moment.AddMinutes(1));
        Assert.Equal(first, notification.Link);

        notification.Repeat(null, "Тема", null, Moment.AddMinutes(2), link: first + "#comment-2");
        Assert.Equal(first + "#comment-2", notification.Link);
        Assert.Throws<ArgumentOutOfRangeException>(() => notification.Repeat(null, "Тема", null, Moment.AddMinutes(3), link: "/" + new string('x', Notification.LinkMaxLength)));
        Assert.Equal(3, notification.Count);
    }

    [Fact]
    public void A_notification_is_read_once()
    {
        var notification = Make("Тема", null, null);

        Assert.True(notification.MarkRead(Moment.AddMinutes(1)));
        Assert.False(notification.MarkRead(Moment.AddMinutes(2)));
        Assert.Equal((DateTimeOffset?)Moment.AddMinutes(1), notification.ReadAt);
    }

    /// <summary>
    /// A notification about a document.
    /// </summary>
    /// <param name="subject">The subject.</param>
    /// <param name="preview">The preview.</param>
    /// <param name="code">The machine value.</param>
    /// <returns>The notification.</returns>
    private static Notification Make(string subject, string? preview, string? code)
        => new(Guid.CreateVersion7(), NotificationKind.DocumentToSign, null, Guid.CreateVersion7(), subject, preview, code, "/documents/1", Moment);
}
