using System.Net;
using System.Security.Cryptography;
using System.Text;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Net;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Integrations.UnitTests.Webhooks;

/// <summary>
/// The rules of the webhooks without a database.
/// </summary>
public sealed class WebhookDomainTests
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The author of the document.
    /// </summary>
    private static readonly Guid Author = Guid.NewGuid();

    /// <summary>
    /// A signer of the document.
    /// </summary>
    private static readonly Guid Signer = Guid.NewGuid();

    [Theory]
    [InlineData("https://hooks.example.com/odc", "https://hooks.example.com/odc")]
    [InlineData("https://hooks.example.com:8443/odc?key=1", "https://hooks.example.com:8443/odc?key=1")]
    [InlineData("HTTPS://Hooks.Example.com", "https://hooks.example.com/")]
    public void An_address_of_the_internet_is_kept_as_it_is_read(string typed, string kept)
        => Assert.Equal(kept, WebhookAddress.Normalize(typed, [443, 8443]));

    [Theory]
    [InlineData("http://hooks.example.com/")]
    [InlineData("ftp://hooks.example.com/")]
    [InlineData("/odc")]
    [InlineData("https://user:secret@hooks.example.com/")]
    [InlineData("https://hooks.example.com/#part")]
    [InlineData("https://hooks.example.com:5432/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://2130706433/")]
    [InlineData("https://0x7f.1/")]
    [InlineData("https://[::1]/")]
    [InlineData("https://localhost/")]
    [InlineData("https://intranet/")]
    [InlineData("https://db.internal/")]
    [InlineData("https://printer.local/")]
    [InlineData("https://printer.local./")]
    public void An_address_that_leads_elsewhere_is_refused(string typed)
        => Assert.Throws<DomainException>(() => WebhookAddress.Normalize(typed, [443, 8443]));

    [Theory]
    [InlineData("10.0.0.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("2002:7f00:1::", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700::1111", true)]
    public void Only_public_addresses_are_connected_to(string address, bool expected)
        => Assert.Equal(expected, PublicAddresses.IsPublic(IPAddress.Parse(address)));

    [Fact]
    public void A_progress_is_told_by_where_the_document_stands()
    {
        var sent = Now.AddHours(-1);

        // Sent, signed by one of several, signed by the last, declined, withdrawn.
        Assert.Equal([WebhookEvents.Submitted], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, Now, null), Author, Now));
        Assert.Equal([WebhookEvents.Signed], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, sent, null), Signer, Now));
        Assert.Equal([WebhookEvents.Signed, WebhookEvents.Completed], DocumentEvents.Of(Document(DocumentSigningStage.Signed, sent, Now), Signer, Now));
        Assert.Equal([WebhookEvents.Refused], DocumentEvents.Of(Document(DocumentSigningStage.Rejected, sent, Now), Signer, Now));
        Assert.Equal([WebhookEvents.Withdrawn], DocumentEvents.Of(Document(DocumentSigningStage.Other, null, null), Author, Now));

        // The author signs their own document; one that signs it at the end completes it.
        Assert.Equal([WebhookEvents.Signed], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, sent, null), Author, Now));
    }

    [Fact]
    public void A_progress_is_named_by_what_was_done_when_the_message_says_so()
    {
        var sent = Now.AddHours(-1);

        // An approval and an acknowledgement are no signatures; the last one completes the route, an approved one too.
        Assert.Equal([WebhookEvents.Approved], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, sent, null), Signer, Now, DocumentProgressStep.Approved));
        Assert.Equal([WebhookEvents.Acknowledged], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, sent, null), Signer, Now, DocumentProgressStep.Acknowledged));
        Assert.Equal([WebhookEvents.Approved, WebhookEvents.Completed], DocumentEvents.Of(Document(DocumentSigningStage.Approved, sent, Now), Signer, Now, DocumentProgressStep.Approved));
        Assert.Equal([WebhookEvents.Acknowledged, WebhookEvents.Completed], DocumentEvents.Of(Document(DocumentSigningStage.Signed, sent, Now), Signer, Now, DocumentProgressStep.Acknowledged));
        Assert.Equal([WebhookEvents.Signed, WebhookEvents.Completed], DocumentEvents.Of(Document(DocumentSigningStage.Signed, sent, Now), Signer, Now, DocumentProgressStep.Signed));
        Assert.Equal([WebhookEvents.Refused], DocumentEvents.Of(Document(DocumentSigningStage.Rejected, sent, Now), Signer, Now, DocumentProgressStep.Refused));

        // The seal of the organization is an event of its own, not another signature.
        Assert.Equal([WebhookEvents.Sealed], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, sent, null), Signer, Now, DocumentProgressStep.Sealed));
        Assert.Equal([WebhookEvents.Sealed, WebhookEvents.Completed], DocumentEvents.Of(Document(DocumentSigningStage.Signed, sent, Now), Signer, Now, DocumentProgressStep.Sealed));

        // The author who signs at once after sending: the step tells the two apart, the moments do not.
        Assert.Equal([WebhookEvents.Submitted], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, Now, null), Author, Now, DocumentProgressStep.Sent));
        Assert.Equal([WebhookEvents.Signed], DocumentEvents.Of(Document(DocumentSigningStage.InSigning, Now, null), Author, Now, DocumentProgressStep.Signed));

        // A message written before the step was recorded completes an approved route as well.
        Assert.Equal([WebhookEvents.Signed, WebhookEvents.Completed], DocumentEvents.Of(Document(DocumentSigningStage.Approved, sent, Now), Signer, Now));
    }

    [Fact]
    public void A_late_message_tells_nothing_the_document_left_behind()
    {
        // Signed, then withdrawn; signed, then sent again.
        Assert.Empty(DocumentEvents.Of(Document(DocumentSigningStage.Other, null, null), Signer, Now));
        Assert.Empty(DocumentEvents.Of(Document(DocumentSigningStage.InSigning, Now.AddMinutes(5), null), Signer, Now));

        // The first signature delivered after the last one completes nothing by itself.
        Assert.Equal([WebhookEvents.Signed], DocumentEvents.Of(Document(DocumentSigningStage.Signed, Now.AddHours(-1), Now.AddMinutes(5)), Signer, Now));
    }

    [Fact]
    public void The_signature_is_the_hmac_of_the_time_and_the_body()
    {
        const string secret = "odc_whsec_test";
        const string body = """{"id":"1"}""";

        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("1798102800." + body)));

        Assert.Equal("v1=" + expected, WebhookSignature.Sign(secret, 1798102800, body));
        Assert.NotEqual("v1=" + expected, WebhookSignature.Sign(secret, 1798102801, body));
    }

    [Fact]
    public void The_pauses_double_up_to_six_hours_and_the_tenth_failure_is_the_last()
    {
        var delivery = Delivery();
        double[] minutes = [1, 2, 4, 8, 16, 32, 64, 128, 256];
        foreach (var pause in minutes)
        {
            delivery.Failed(WebhookFailure.Status, 500, Now);
            Assert.Equal((WebhookDeliveryStatus.Pending, Now.AddMinutes(pause)), (delivery.Status, delivery.NextAttemptAt));
        }

        delivery.Failed(WebhookFailure.Timeout, null, Now);

        Assert.Equal((WebhookDeliveryStatus.Dead, WebhookDelivery.MaxAttempts, (DateTimeOffset?)Now), (delivery.Status, delivery.Attempts, delivery.FinishedAt));
        Assert.Equal(TimeSpan.FromHours(6), WebhookDelivery.PauseAfter(20));

        delivery.Requeue(Now.AddDays(1));
        Assert.Equal((WebhookDeliveryStatus.Pending, 0, (DateTimeOffset?)null), (delivery.Status, delivery.Attempts, delivery.FinishedAt));
    }

    [Fact]
    public void Failures_in_a_row_or_a_gone_address_switch_a_webhook_off_and_a_person_switches_it_on()
    {
        var webhook = Webhook();
        Assert.False(webhook.Failed(gone: false, 3, Now));
        Assert.False(webhook.Failed(gone: false, 3, Now));
        webhook.Succeeded();
        Assert.False(webhook.Failed(gone: false, 3, Now));
        Assert.False(webhook.Failed(gone: false, 3, Now));
        Assert.True(webhook.Failed(gone: false, 3, Now));
        Assert.Equal((false, (DateTimeOffset?)Now, (WebhookDisabling?)WebhookDisabling.TooManyFailures), (webhook.IsActive, webhook.DisabledAt, webhook.DisabledReason));

        // A delivery under way meanwhile switches it off no second time.
        Assert.False(webhook.Failed(gone: true, 3, Now));

        webhook.Set("Облік", webhook.Url, [WebhookEvents.Signed], isActive: true);
        Assert.Equal((true, 0, (WebhookDisabling?)null), (webhook.IsActive, webhook.ConsecutiveFailures, webhook.DisabledReason));
        Assert.True(webhook.Failed(gone: true, 3, Now));
        Assert.Equal(WebhookDisabling.Gone, webhook.DisabledReason);
    }

    [Fact]
    public void A_webhook_tells_only_of_known_events()
    {
        var webhook = Webhook();

        Assert.Throws<DomainException>(() => webhook.Set("Облік", webhook.Url, [], isActive: true));
        Assert.Throws<DomainException>(() => webhook.Set("Облік", webhook.Url, [WebhookEvents.Ping], isActive: true));
    }

    /// <summary>
    /// A document at a point of its signing.
    /// </summary>
    /// <param name="stage">Where it stands.</param>
    /// <param name="submittedAt">When it was sent.</param>
    /// <param name="completedAt">When its signing ended.</param>
    /// <returns>The facts.</returns>
    private static DocumentSigningFactsDto Document(DocumentSigningStage stage, DateTimeOffset? submittedAt, DateTimeOffset? completedAt)
        => new(Guid.NewGuid(), "1-2026", "Назва", null, stage, Author, [], [], [], [], submittedAt, completedAt, null, true);

    /// <summary>
    /// A new delivery.
    /// </summary>
    /// <returns>The delivery.</returns>
    private static WebhookDelivery Delivery() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), WebhookEvents.Signed, "{}", Now);

    /// <summary>
    /// A webhook that tells of signatures.
    /// </summary>
    /// <returns>The webhook.</returns>
    private static WebhookSubscription Webhook()
    {
        var webhook = new WebhookSubscription(Author);
        webhook.Set("Облік", "https://hooks.example.com/", [WebhookEvents.Signed], isActive: true);
        return webhook;
    }
}
