using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261224193654_NotificationDeliveryAndApiKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "api_keys",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                secret_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                scopes = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                security_stamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_used_address = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                end_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_api_keys", x => x.id);
                table.CheckConstraint("ck_api_keys_end", "(ended_at IS NULL) = (end_reason IS NULL)");
                table.CheckConstraint("ck_api_keys_end_reason", "\"end_reason\" IN ('Revoked', 'RevokedByAdministrator', 'Expired', 'AccountChanged', 'Restored')");
                table.CheckConstraint("ck_api_keys_expires_at", "expires_at > created_at");
                table.CheckConstraint("ck_api_keys_secret_hash", "octet_length(secret_hash) = 32");
                table.ForeignKey(
                    name: "fk_api_keys_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_api_keys_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "notification_digests",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                last_run_on = table.Column<DateOnly>(type: "date", nullable: true),
                claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_digest_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_digests", x => x.user_id);
                table.ForeignKey(
                    name: "fk_notification_digests_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "notification_emails",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                entity_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The item in the organization's database (a document, a chat) or a request, a news article of the master; no foreign key."),
                queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_emails", x => x.id);
                table.ForeignKey(
                    name: "fk_notification_emails_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "notification_preferences",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                category = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                email = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_preferences", x => new { x.user_id, x.category });
                table.CheckConstraint("ck_notification_preferences_category", "\"category\" IN ('DocumentsAction', 'DocumentsProgress', 'Chats', 'News', 'Requests')");
                table.CheckConstraint("ck_notification_preferences_email", "\"email\" IN ('Off', 'Immediately', 'Digest')");
                table.ForeignKey(
                    name: "fk_notification_preferences_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "notification_settings",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                email_enabled = table.Column<bool>(type: "boolean", nullable: false),
                digest_hour = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_settings", x => x.user_id);
                table.CheckConstraint("ck_notification_settings_digest_hour", "digest_hour BETWEEN 0 AND 23");
                table.ForeignKey(
                    name: "fk_notification_settings_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_document",
            table: "audit_entries",
            columns: new[] { "entity_id", "occurred_at" },
            filter: "entity_type = 'Document'");

        migrationBuilder.CreateIndex(
            name: "ix_api_keys_ended_at",
            table: "api_keys",
            column: "ended_at",
            filter: "ended_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_api_keys_organization_id_created_at",
            table: "api_keys",
            columns: new[] { "organization_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_api_keys_user_id_created_at",
            table: "api_keys",
            columns: new[] { "user_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_notification_emails_queued_at",
            table: "notification_emails",
            column: "queued_at");

        migrationBuilder.CreateIndex(
            name: "ix_notification_emails_user_id_queued_at",
            table: "notification_emails",
            columns: new[] { "user_id", "queued_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "api_keys");

        migrationBuilder.DropTable(
            name: "notification_digests");

        migrationBuilder.DropTable(
            name: "notification_emails");

        migrationBuilder.DropTable(
            name: "notification_preferences");

        migrationBuilder.DropTable(
            name: "notification_settings");

        migrationBuilder.DropIndex(
            name: "ix_audit_entries_document",
            table: "audit_entries");
    }
}
