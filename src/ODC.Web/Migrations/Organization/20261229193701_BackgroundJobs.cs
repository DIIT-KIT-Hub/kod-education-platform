using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261229193701_BackgroundJobs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.CreateTable(
            name: "background_jobs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                state = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                requested_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                parameters_version = table.Column<int>(type: "integer", nullable: false),
                parameters = table.Column<string>(type: "text", nullable: false, comment: "Encrypted with Data Protection; empty once the job ended"),
                request_key = table.Column<Guid>(type: "uuid", nullable: true),
                order_seal = table.Column<string>(type: "text", nullable: false, comment: "Who ordered what, sealed with Data Protection: the row alone runs nothing"),
                confirmation_seal = table.Column<string>(type: "text", nullable: true),
                result_seal = table.Column<string>(type: "text", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                postponed = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lease_token = table.Column<Guid>(type: "uuid", nullable: true),
                leased_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cancel_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                source_storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                source_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                source_size = table.Column<long>(type: "bigint", nullable: true),
                source_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                result_storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                result_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                result_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                result_size = table.Column<long>(type: "bigint", nullable: true),
                report = table.Column<string>(type: "text", nullable: true, comment: "Encrypted with Data Protection: it names people"),
                problem_count = table.Column<int>(type: "integer", nullable: false),
                error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_background_jobs", x => x.id);
                table.CheckConstraint("ck_background_jobs_confirmation", "direction = 'Import' OR (confirmed_at IS NULL AND confirmation_seal IS NULL AND state <> 'AwaitingConfirmation')");
                table.CheckConstraint("ck_background_jobs_direction", "\"direction\" IN ('Export', 'Import')");
                table.CheckConstraint("ck_background_jobs_lease", "(state = 'Running') = (lease_token IS NOT NULL) AND (lease_token IS NULL) = (leased_until IS NULL)");
                table.CheckConstraint("ck_background_jobs_result", "result_storage_key IS NULL OR (direction = 'Export' AND result_name IS NOT NULL AND result_type IS NOT NULL AND result_size IS NOT NULL)");
                table.CheckConstraint("ck_background_jobs_source", "source_storage_key IS NULL OR (direction = 'Import' AND source_name IS NOT NULL AND source_size IS NOT NULL AND source_sha256 IS NOT NULL)");
                table.CheckConstraint("ck_background_jobs_state", "\"state\" IN ('Queued', 'Running', 'AwaitingConfirmation', 'Succeeded', 'Failed', 'Cancelled', 'Expired')");
                table.ForeignKey(
                    name: "fk_background_jobs_members_requested_by_id",
                    column: x => x.requested_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.AddCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations",
            sql: "\"area\" IN ('Chats', 'Documents', 'Requests', 'Jobs')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'AppealToReturn', 'AppealFirstReview', 'AppealExtensionNotice', 'DocumentAnnulled', 'ExportReady', 'ExportFailed', 'ImportReady', 'ImportFinished', 'ImportFailed')");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_due",
            table: "background_jobs",
            columns: new[] { "direction", "next_attempt_at", "id" },
            filter: "state = 'Queued'");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_expiry",
            table: "background_jobs",
            column: "expires_at",
            filter: "expires_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_request",
            table: "background_jobs",
            columns: new[] { "requested_by_id", "request_key" },
            unique: true,
            filter: "request_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_requested_by_id_created_at",
            table: "background_jobs",
            columns: new[] { "requested_by_id", "created_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_running",
            table: "background_jobs",
            column: "direction",
            unique: true,
            filter: "state = 'Running'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "background_jobs");

        migrationBuilder.DropCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.AddCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations",
            sql: "\"area\" IN ('Chats', 'Documents', 'Requests')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'AppealToReturn', 'AppealFirstReview', 'AppealExtensionNotice', 'DocumentAnnulled')");
    }
}
