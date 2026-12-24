using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Integrations.Webhooks.Persistence;

/// <summary>
/// Maps the webhooks of an organization and the queue of their deliveries.
/// </summary>
internal sealed class WebhookConfiguration : IEntityTypeConfiguration<WebhookSubscription>, IEntityTypeConfiguration<WebhookDelivery>
{
    /// <summary>
    /// The unique index of the names of the webhooks.
    /// </summary>
    public const string NameIndex = "ix_webhook_subscriptions_name";

    /// <summary>
    /// The unique index that delivers one event to one webhook once.
    /// </summary>
    public const string EventIndex = "ix_webhook_deliveries_subscription_id_event_id_event_type";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WebhookSubscription> builder)
    {
        builder.ToTable("webhook_subscriptions", static table =>
        {
            table.HasCheckConstraint("ck_webhook_subscriptions_url", "url LIKE 'https://%'");
            table.HasCheckConstraint("ck_webhook_subscriptions_disabled", "(disabled_at IS NULL) = (disabled_reason IS NULL)");
        });
        builder.Property(static s => s.Name).HasMaxLength(WebhookSubscription.NameMaxLength).HasColumnType("citext");
        builder.Property(static s => s.Url).HasMaxLength(WebhookAddress.MaxLength);
        builder.Property(static s => s.Secret).HasMaxLength(WebhookSubscription.SecretMaxLength);
        builder.Property(static s => s.Events).HasMaxLength(WebhookSubscription.EventsMaxLength);
        builder.Property(static s => s.CreatedById).HasComment("The account that set it up; no foreign key: the webhook is the organization's and outlives the person's copy in members.");

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static s => s.Name).IsUnique().HasDatabaseName(NameIndex);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WebhookDelivery> builder)
    {
        builder.ToTable("webhook_deliveries");
        ModelRules.AsQueue(builder);
        builder.Property(static d => d.EventType).HasMaxLength(WebhookDelivery.EventTypeMaxLength);
        builder.Property(static d => d.Payload).HasColumnType("jsonb");
        builder.HasIndex(static d => new { d.SubscriptionId, d.EventId, d.EventType }).IsUnique().HasDatabaseName(EventIndex);

        // The log of a webhook, newest first.
        builder.HasIndex(static d => new { d.SubscriptionId, d.CreatedAt });

        // The due ones, and those past their retention.
        builder.HasIndex(static d => d.NextAttemptAt).HasFilter("status = 'Pending'");
        builder.HasIndex(static d => d.FinishedAt).HasFilter("finished_at IS NOT NULL");
        builder.HasOne<WebhookSubscription>().WithMany().HasForeignKey(static d => d.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
    }
}
