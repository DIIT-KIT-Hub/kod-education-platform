using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261225000843_SignInProvidersChannelsAndBackups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "push",
            table: "notification_preferences",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "telegram",
            table: "notification_preferences",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "backup_runs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "organizations.id; no foreign key: the row outlives the organization. Null: the platform"),
                code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                trigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                requested_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "users.id; no foreign key: the row outlives the account"),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                folder = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                size_bytes = table.Column<long>(type: "bigint", nullable: true),
                verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                problem = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_backup_runs", x => x.id);
                table.CheckConstraint("ck_backup_runs_outcome", "\"outcome\" IN ('Queued', 'Running', 'Succeeded', 'Failed', 'Interrupted')");
                table.CheckConstraint("ck_backup_runs_trigger", "\"trigger\" IN ('Scheduled', 'Operator', 'Administrator')");
            });

        migrationBuilder.CreateTable(
            name: "identity_providers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                issuer = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                client_identifier = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                secret = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_providers", x => x.id);
                table.CheckConstraint("ck_identity_providers_issuer", "issuer LIKE 'https://%'");
                table.CheckConstraint("ck_identity_providers_name_length", "char_length(\"name\") <= 64");
            });

        migrationBuilder.CreateTable(
            name: "notification_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                entity_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The item in the organization's database (a document, a chat) or a request, a news article of the master; no foreign key."),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_messages", x => x.id);
                table.CheckConstraint("ck_notification_messages_channel", "\"channel\" IN ('Email', 'Push', 'Telegram')");
                table.ForeignKey(
                    name: "fk_notification_messages_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "push_subscriptions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                endpoint = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                p256dh = table.Column<string>(type: "character varying(87)", maxLength: 87, nullable: false),
                auth = table.Column<string>(type: "character varying(22)", maxLength: 22, nullable: false),
                browser = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_success_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failures = table.Column<int>(type: "integer", nullable: false),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_subscriptions", x => x.id);
                table.CheckConstraint("ck_push_subscriptions_failures", "failures >= 0");
                table.ForeignKey(
                    name: "fk_push_subscriptions_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "telegram_bots",
            columns: table => new
            {
                bot_id = table.Column<long>(type: "bigint", nullable: false),
                next_update_id = table.Column<long>(type: "bigint", nullable: false),
                read_by = table.Column<Guid>(type: "uuid", nullable: false),
                read_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_telegram_bots", x => x.bot_id);
            });

        migrationBuilder.CreateTable(
            name: "telegram_link_codes",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                code_hash = table.Column<string>(type: "character varying(43)", maxLength: 43, nullable: false),
                stamp_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_telegram_link_codes", x => x.user_id);
                table.ForeignKey(
                    name: "fk_telegram_link_codes_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "telegram_links",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                chat_id = table.Column<long>(type: "bigint", nullable: false),
                linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_telegram_links", x => x.user_id);
                table.ForeignKey(
                    name: "fk_telegram_links_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "identity_provider_domains",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                domain = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_provider_domains", x => x.id);
                table.CheckConstraint("ck_identity_provider_domains_domain", "domain = lower(domain) AND domain LIKE '%_._%'");
                table.ForeignKey(
                    name: "fk_identity_provider_domains_identity_providers_provider_id",
                    column: x => x.provider_id,
                    principalTable: "identity_providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_preferences_push",
            table: "notification_preferences",
            sql: "\"push\" IN ('Off', 'Immediately', 'Digest')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_preferences_push_at_once",
            table: "notification_preferences",
            sql: "push <> 'Digest'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_preferences_telegram",
            table: "notification_preferences",
            sql: "\"telegram\" IN ('Off', 'Immediately', 'Digest')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_preferences_telegram_at_once",
            table: "notification_preferences",
            sql: "telegram <> 'Digest'");

        migrationBuilder.CreateIndex(
            name: "ix_backup_runs_organization_id_started_at",
            table: "backup_runs",
            columns: new[] { "organization_id", "started_at" });

        migrationBuilder.CreateIndex(
            name: "ix_backup_runs_queued",
            table: "backup_runs",
            column: "organization_id",
            unique: true,
            filter: "outcome = 'Queued'")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_backup_runs_started_at_id",
            table: "backup_runs",
            columns: new[] { "started_at", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_identity_provider_domains_domain",
            table: "identity_provider_domains",
            column: "domain",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_identity_provider_domains_provider_id",
            table: "identity_provider_domains",
            column: "provider_id");

        migrationBuilder.CreateIndex(
            name: "ix_identity_providers_name",
            table: "identity_providers",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_notification_messages_sent_at",
            table: "notification_messages",
            column: "sent_at");

        migrationBuilder.CreateIndex(
            name: "ix_notification_messages_user_id_channel_sent_at",
            table: "notification_messages",
            columns: new[] { "user_id", "channel", "sent_at" });

        migrationBuilder.CreateIndex(
            name: "ix_push_subscriptions_endpoint",
            table: "push_subscriptions",
            column: "endpoint",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_push_subscriptions_user_id_created_at",
            table: "push_subscriptions",
            columns: new[] { "user_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_telegram_link_codes_code_hash",
            table: "telegram_link_codes",
            column: "code_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_telegram_links_chat_id",
            table: "telegram_links",
            column: "chat_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "backup_runs");

        migrationBuilder.DropTable(
            name: "identity_provider_domains");

        migrationBuilder.DropTable(
            name: "notification_messages");

        migrationBuilder.DropTable(
            name: "push_subscriptions");

        migrationBuilder.DropTable(
            name: "telegram_bots");

        migrationBuilder.DropTable(
            name: "telegram_link_codes");

        migrationBuilder.DropTable(
            name: "telegram_links");

        migrationBuilder.DropTable(
            name: "identity_providers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_preferences_push",
            table: "notification_preferences");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_preferences_push_at_once",
            table: "notification_preferences");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_preferences_telegram",
            table: "notification_preferences");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_preferences_telegram_at_once",
            table: "notification_preferences");

        migrationBuilder.DropColumn(
            name: "push",
            table: "notification_preferences");

        migrationBuilder.DropColumn(
            name: "telegram",
            table: "notification_preferences");
    }
}
