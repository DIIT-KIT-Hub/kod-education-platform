using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261224193714_RouteStagesDocumentCardAndWebhooks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_routes_signing_mode",
            table: "saved_routes");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_documents_author_id",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_documents_organization_unit_id",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_archived_from",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_signing_mode",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_status",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_versions_signing_mode",
            table: "document_sent_versions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers");

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "saved_route_signers",
            type: "uuid",
            nullable: false,
            comment: "The participant's account; no foreign key: a person of another organization may have no copy in members yet.",
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldComment: "The signer's account; no foreign key: a person of another organization may have no copy in members yet.");

        migrationBuilder.AddColumn<string>(
            name: "role",
            table: "saved_route_signers",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Sign");

        migrationBuilder.AddColumn<int>(
            name: "stage",
            table: "saved_route_signers",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<string>(
            name: "role",
            table: "document_signers",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Sign");

        migrationBuilder.AddColumn<int>(
            name: "stage",
            table: "document_signers",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<string>(
            name: "role",
            table: "document_sent_version_signers",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Sign");

        migrationBuilder.AddColumn<int>(
            name: "stage",
            table: "document_sent_version_signers",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        // Every participant of a route written before was a signer. A sequential route becomes a stage per person, in
        // their order (numbered from 1); a parallel one a single stage, the default. The defaults served only the rows
        // that were there: the application names the role and the stage of every row it writes.
        migrationBuilder.Sql(
            """
            UPDATE document_signers AS s SET stage = s."order"
            FROM documents AS d WHERE d.id = s.document_id AND d.signing_mode = 'Sequential';

            UPDATE document_sent_version_signers AS s SET stage = s."order"
            FROM document_sent_versions AS v WHERE v.id = s.sent_version_id AND v.signing_mode = 'Sequential';

            UPDATE saved_route_signers AS s SET stage = s."order"
            FROM saved_routes AS r WHERE r.id = s.route_id AND r.signing_mode = 'Sequential';

            ALTER TABLE document_signers ALTER COLUMN role DROP DEFAULT, ALTER COLUMN stage DROP DEFAULT;
            ALTER TABLE document_sent_version_signers ALTER COLUMN role DROP DEFAULT, ALTER COLUMN stage DROP DEFAULT;
            ALTER TABLE saved_route_signers ALTER COLUMN role DROP DEFAULT, ALTER COLUMN stage DROP DEFAULT;
            """);

        migrationBuilder.DropColumn(
            name: "signing_mode",
            table: "saved_routes");

        migrationBuilder.DropColumn(
            name: "signing_mode",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "signing_mode",
            table: "document_sent_versions");

        migrationBuilder.CreateTable(
            name: "document_comments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_comments", x => x.id);
                table.CheckConstraint("ck_document_comments_body", "(body = '') = (deleted_at IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_document_comments_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_comments_members_author_id",
                    column: x => x.author_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_views",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                first_viewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_viewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                view_count = table.Column<int>(type: "integer", nullable: false),
                last_downloaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                download_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_views", x => new { x.document_id, x.member_id });
                table.CheckConstraint("ck_document_views_counts", "view_count >= 0 AND download_count >= 0");
                table.ForeignKey(
                    name: "fk_document_views_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_views_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "notification_deliveries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_deliveries", x => x.id);
                table.CheckConstraint("ck_notification_deliveries_channel", "\"channel\" IN ('Email')");
                table.CheckConstraint("ck_notification_deliveries_state", "\"state\" IN ('Waiting', 'Sent', 'Deferred')");
                table.ForeignKey(
                    name: "fk_notification_deliveries_notification_notification_id",
                    column: x => x.notification_id,
                    principalTable: "notifications",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "webhook_subscriptions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                secret = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                events = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The account that set it up; no foreign key: the webhook is the organization's and outlives the person's copy in members."),
                consecutive_failures = table.Column<int>(type: "integer", nullable: false),
                disabled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                disabled_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_webhook_subscriptions", x => x.id);
                table.CheckConstraint("ck_webhook_subscriptions_disabled", "(disabled_at IS NULL) = (disabled_reason IS NULL)");
                table.CheckConstraint("ck_webhook_subscriptions_disabled_reason", "\"disabled_reason\" IN ('TooManyFailures', 'Gone')");
                table.CheckConstraint("ck_webhook_subscriptions_name_length", "char_length(\"name\") <= 64");
                table.CheckConstraint("ck_webhook_subscriptions_url", "url LIKE 'https://%'");
            });

        migrationBuilder.CreateTable(
            name: "webhook_deliveries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_status_code = table.Column<int>(type: "integer", nullable: true),
                last_failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_webhook_deliveries", x => x.id);
                table.CheckConstraint("ck_webhook_deliveries_last_failure", "\"last_failure\" IN ('Status', 'Timeout', 'Connection', 'AddressRefused', 'SecretUnreadable')");
                table.CheckConstraint("ck_webhook_deliveries_status", "\"status\" IN ('Pending', 'Delivered', 'Dead')");
                table.ForeignKey(
                    name: "fk_webhook_deliveries_webhook_subscriptions_subscription_id",
                    column: x => x.subscription_id,
                    principalTable: "webhook_subscriptions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_route_signers_role",
            table: "saved_route_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_route_signers_stage",
            table: "saved_route_signers",
            sql: "stage >= 1");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment')");

        migrationBuilder.CreateIndex(
            name: "ix_documents_author_id_created_at",
            table: "documents",
            columns: new[] { "author_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_created_at",
            table: "documents",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "ix_documents_organization_unit_id_created_at",
            table: "documents",
            columns: new[] { "organization_unit_id", "created_at" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_archived_from",
            table: "documents",
            sql: "\"archived_from\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived', 'Approved')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_status",
            table: "documents",
            sql: "\"status\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived', 'Approved')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_role",
            table: "document_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_stage",
            table: "document_signers",
            sql: "stage >= 1");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_role",
            table: "document_sent_version_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_stage",
            table: "document_sent_version_signers",
            sql: "stage >= 1");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed')");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_document",
            table: "audit_entries",
            columns: new[] { "entity_id", "occurred_at" },
            filter: "entity_type = 'Document'");

        migrationBuilder.CreateIndex(
            name: "ix_document_comments_author_id",
            table: "document_comments",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_comments_document_id_created_at",
            table: "document_comments",
            columns: new[] { "document_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_document_views_member_id",
            table: "document_views",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_notification_deliveries_created_at_waiting",
            table: "notification_deliveries",
            column: "created_at",
            filter: "state = 'Waiting'");

        migrationBuilder.CreateIndex(
            name: "ix_notification_deliveries_notification_id_channel",
            table: "notification_deliveries",
            columns: new[] { "notification_id", "channel" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_finished_at",
            table: "webhook_deliveries",
            column: "finished_at",
            filter: "finished_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_next_attempt_at",
            table: "webhook_deliveries",
            column: "next_attempt_at",
            filter: "status = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_subscription_id_created_at",
            table: "webhook_deliveries",
            columns: new[] { "subscription_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_subscription_id_event_id_event_type",
            table: "webhook_deliveries",
            columns: new[] { "subscription_id", "event_id", "event_type" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_webhook_subscriptions_name",
            table: "webhook_subscriptions",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "document_comments");

        migrationBuilder.DropTable(
            name: "document_views");

        migrationBuilder.DropTable(
            name: "notification_deliveries");

        migrationBuilder.DropTable(
            name: "webhook_deliveries");

        migrationBuilder.DropTable(
            name: "webhook_subscriptions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_route_signers_role",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_route_signers_stage",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_documents_author_id_created_at",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_documents_created_at",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_documents_organization_unit_id_created_at",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_archived_from",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_status",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_role",
            table: "document_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_stage",
            table: "document_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_role",
            table: "document_sent_version_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_stage",
            table: "document_sent_version_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers");

        migrationBuilder.DropIndex(
            name: "ix_audit_entries_document",
            table: "audit_entries");

        migrationBuilder.AddColumn<string>(
            name: "signing_mode",
            table: "saved_routes",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Parallel");

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "saved_route_signers",
            type: "uuid",
            nullable: false,
            comment: "The signer's account; no foreign key: a person of another organization may have no copy in members yet.",
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldComment: "The participant's account; no foreign key: a person of another organization may have no copy in members yet.");

        migrationBuilder.AddColumn<string>(
            name: "signing_mode",
            table: "documents",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Parallel");

        migrationBuilder.AddColumn<string>(
            name: "signing_mode",
            table: "document_sent_versions",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Parallel");

        // A route of several stages was sequential, any other parallel (the default). Routes with other roles than a
        // signer, and documents approved without a signature, have no earlier form: the checks below refuse them.
        migrationBuilder.Sql(
            """
            UPDATE documents AS d SET signing_mode = 'Sequential'
            WHERE (SELECT count(DISTINCT s.stage) FROM document_signers AS s WHERE s.document_id = d.id) > 1;

            UPDATE document_sent_versions AS v SET signing_mode = 'Sequential'
            WHERE (SELECT count(DISTINCT s.stage) FROM document_sent_version_signers AS s WHERE s.sent_version_id = v.id) > 1;

            UPDATE saved_routes AS r SET signing_mode = 'Sequential'
            WHERE (SELECT count(DISTINCT s.stage) FROM saved_route_signers AS s WHERE s.route_id = r.id) > 1;

            ALTER TABLE documents ALTER COLUMN signing_mode DROP DEFAULT;
            ALTER TABLE document_sent_versions ALTER COLUMN signing_mode DROP DEFAULT;
            ALTER TABLE saved_routes ALTER COLUMN signing_mode DROP DEFAULT;
            """);

        migrationBuilder.DropColumn(
            name: "role",
            table: "saved_route_signers");

        migrationBuilder.DropColumn(
            name: "stage",
            table: "saved_route_signers");

        migrationBuilder.DropColumn(
            name: "role",
            table: "document_signers");

        migrationBuilder.DropColumn(
            name: "stage",
            table: "document_signers");

        migrationBuilder.DropColumn(
            name: "role",
            table: "document_sent_version_signers");

        migrationBuilder.DropColumn(
            name: "stage",
            table: "document_sent_version_signers");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_routes_signing_mode",
            table: "saved_routes",
            sql: "\"signing_mode\" IN ('Parallel', 'Sequential')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned')");

        migrationBuilder.CreateIndex(
            name: "ix_documents_author_id",
            table: "documents",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_organization_unit_id",
            table: "documents",
            column: "organization_unit_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_archived_from",
            table: "documents",
            sql: "\"archived_from\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_signing_mode",
            table: "documents",
            sql: "\"signing_mode\" IN ('Parallel', 'Sequential')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_status",
            table: "documents",
            sql: "\"status\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_versions_signing_mode",
            table: "document_sent_versions",
            sql: "\"signing_mode\" IN ('Parallel', 'Sequential')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected')");
    }
}
