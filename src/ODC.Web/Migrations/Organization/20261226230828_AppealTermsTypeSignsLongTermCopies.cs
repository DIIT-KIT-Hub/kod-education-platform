using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261226230828_AppealTermsTypeSignsLongTermCopies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_closed",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_outcome",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_state",
            table: "appeals");

        migrationBuilder.DropIndex(
            name: "ix_appeal_notices_appeal_id_due_on_day",
            table: "appeal_notices");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeal_actions_kind",
            table: "appeal_actions");

        migrationBuilder.AddColumn<string>(
            name: "signs",
            table: "document_types",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "extension_decided_by",
            table: "appeals",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "extension_ground",
            table: "appeals",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "extension_notice_by",
            table: "appeals",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "finish_by",
            table: "appeals",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "previous_appeal_id",
            table: "appeals",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "redirect_informed_on",
            table: "appeals",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "return_planned",
            table: "appeals",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "return_reason",
            table: "appeals",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "returned_on",
            table: "appeals",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "set_aside_decided_by",
            table: "appeals",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "set_aside_decided_on",
            table: "appeals",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "set_aside_informed_on",
            table: "appeals",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "set_aside_reason",
            table: "appeals",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "subject",
            table: "appeal_notices",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Answer");

        migrationBuilder.CreateTable(
            name: "long_term_copies",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                signature_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                form = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                size = table.Column<long>(type: "bigint", nullable: true),
                previous_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                previous_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                previous_size = table.Column<long>(type: "bigint", nullable: true),
                stamp_count = table.Column<int>(type: "integer", nullable: false),
                first_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                authority = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                authority_valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                renew_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                pending_validation_data = table.Column<byte[]>(type: "bytea", nullable: true),
                failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failed_attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                damaged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_long_term_copies", x => x.id);
                table.CheckConstraint("ck_long_term_copies_attempts", "num_nulls(failure, failed_at, next_attempt_at) IN (0, 3)");
                table.CheckConstraint("ck_long_term_copies_counts", "stamp_count >= 0 AND failed_attempts >= 0");
                table.CheckConstraint("ck_long_term_copies_failure", "\"failure\" IN ('AuthorityUnavailable', 'AuthorityNotAllowed', 'AuthorityRefused', 'StampInvalid', 'AuthorityUntrusted', 'StatusUnknown', 'CertificateRevoked', 'DataMissing', 'Lapsed', 'OriginalDamaged', 'Unreadable', 'Encrypted', 'TooLarge', 'LimitReached', 'CheckFailed', 'NotNeeded')");
                table.CheckConstraint("ck_long_term_copies_file", "num_nulls(storage_key, sha256, size, first_stamped_at, last_stamped_at, authority, authority_valid_until, renew_at) IN (0, 8)");
                table.CheckConstraint("ck_long_term_copies_form", "\"form\" IN ('PadesDocumentTimeStamp', 'CadesArchiveV3')");
                table.CheckConstraint("ck_long_term_copies_format", "\"format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_long_term_copies_previous", "num_nulls(previous_storage_key, previous_sha256, previous_size) IN (0, 3)");
                table.ForeignKey(
                    name: "fk_long_term_copies_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_long_term_copies_document_signature_signature_id",
                    column: x => x.signature_id,
                    principalTable: "document_signatures",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "long_term_copy_stamps",
            columns: table => new
            {
                copy_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                authority = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                authority_serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                digest = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                source_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                result_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_long_term_copy_stamps", x => new { x.copy_id, x.number });
                table.CheckConstraint("ck_long_term_copy_stamps_digest", "\"digest\" IN ('Sha256', 'Sha384', 'Sha512')");
                table.CheckConstraint("ck_long_term_copy_stamps_number", "number > 0");
                table.ForeignKey(
                    name: "fk_long_term_copy_stamps_long_term_copies_copy_id",
                    column: x => x.copy_id,
                    principalTable: "long_term_copies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });













        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'AppealToReturn', 'AppealFirstReview', 'AppealExtensionNotice', 'DocumentAnnulled')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_types_signs",
            table: "document_types",
            sql: "jsonb_typeof(signs) = 'array'");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_previous_appeal_id",
            table: "appeals",
            column: "previous_appeal_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_closed",
            table: "appeals",
            sql: "(state IN ('Redirected', 'NotConsidered', 'Closed', 'Returned')) = (closed_at IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_extension_ground",
            table: "appeals",
            sql: "\"extension_ground\" IN ('LargeVolume', 'SearchInManyData')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_outcome",
            table: "appeals",
            sql: "\"outcome\" IN ('Satisfied', 'Explained', 'Refused', 'Redirected', 'Other', 'Returned')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_return_planned",
            table: "appeals",
            sql: "\"return_planned\" IN ('Improper', 'MissingData')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_return_reason",
            table: "appeals",
            sql: "\"return_reason\" IN ('Improper', 'MissingData')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_returned",
            table: "appeals",
            sql: "(state = 'Returned') = (returned_on IS NOT NULL AND return_reason IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_set_aside_reason",
            table: "appeals",
            sql: "\"set_aside_reason\" IN ('Anonymous', 'Repeated', 'LateComplaint')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_state",
            table: "appeals",
            sql: "\"state\" IN ('Registered', 'InWork', 'Extended', 'Redirected', 'Answered', 'NotConsidered', 'Closed', 'Returned')");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_notices_appeal_id_subject_due_on_day",
            table: "appeal_notices",
            columns: new[] { "appeal_id", "subject", "due_on", "day" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeal_notices_subject",
            table: "appeal_notices",
            sql: "\"subject\" IN ('Answer', 'Return', 'FirstReview', 'ExtensionNotice')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeal_actions_kind",
            table: "appeal_actions",
            sql: "\"kind\" IN ('Registered', 'Assigned', 'Extended', 'Redirected', 'AnswerLinked', 'AnswerUnlinked', 'Answered', 'Closed', 'Reopened', 'FileLinked', 'FileUnlinked', 'Erased', 'ReturnPlanned', 'ReturnUnplanned', 'Returned', 'Shortened', 'SetAside')");

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copies_document_id",
            table: "long_term_copies",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copies_renew_at",
            table: "long_term_copies",
            column: "renew_at");

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copies_signature_id",
            table: "long_term_copies",
            column: "signature_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copy_stamps_stamped_at",
            table: "long_term_copy_stamps",
            column: "stamped_at");

        migrationBuilder.AddForeignKey(
            name: "fk_appeals_appeals_previous_appeal_id",
            table: "appeals",
            column: "previous_appeal_id",
            principalTable: "appeals",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_appeals_appeals_previous_appeal_id",
            table: "appeals");

        migrationBuilder.DropTable(
            name: "long_term_copy_stamps");

        migrationBuilder.DropTable(
            name: "long_term_copies");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_types_signs",
            table: "document_types");

        migrationBuilder.DropIndex(
            name: "ix_appeals_previous_appeal_id",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_closed",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_extension_ground",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_outcome",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_return_planned",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_return_reason",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_returned",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_set_aside_reason",
            table: "appeals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeals_state",
            table: "appeals");

        migrationBuilder.DropIndex(
            name: "ix_appeal_notices_appeal_id_subject_due_on_day",
            table: "appeal_notices");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeal_notices_subject",
            table: "appeal_notices");

        migrationBuilder.DropCheckConstraint(
            name: "ck_appeal_actions_kind",
            table: "appeal_actions");

        migrationBuilder.DropColumn(
            name: "signs",
            table: "document_types");

        migrationBuilder.DropColumn(
            name: "extension_decided_by",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "extension_ground",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "extension_notice_by",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "finish_by",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "previous_appeal_id",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "redirect_informed_on",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "return_planned",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "return_reason",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "returned_on",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "set_aside_decided_by",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "set_aside_decided_on",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "set_aside_informed_on",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "set_aside_reason",
            table: "appeals");

        migrationBuilder.DropColumn(
            name: "subject",
            table: "appeal_notices");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'DocumentAnnulled')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_closed",
            table: "appeals",
            sql: "(state IN ('Redirected', 'NotConsidered', 'Closed')) = (closed_at IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_outcome",
            table: "appeals",
            sql: "\"outcome\" IN ('Satisfied', 'Explained', 'Refused', 'Redirected', 'Other')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeals_state",
            table: "appeals",
            sql: "\"state\" IN ('Registered', 'InWork', 'Extended', 'Redirected', 'Answered', 'NotConsidered', 'Closed')");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_notices_appeal_id_due_on_day",
            table: "appeal_notices",
            columns: new[] { "appeal_id", "due_on", "day" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_appeal_actions_kind",
            table: "appeal_actions",
            sql: "\"kind\" IN ('Registered', 'Assigned', 'Extended', 'Redirected', 'AnswerLinked', 'AnswerUnlinked', 'Answered', 'Closed', 'Reopened', 'FileLinked', 'FileUnlinked', 'Erased')");
    }
}
