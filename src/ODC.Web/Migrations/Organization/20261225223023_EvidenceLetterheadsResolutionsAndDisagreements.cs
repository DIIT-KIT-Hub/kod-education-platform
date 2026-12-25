using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261225223023_EvidenceLetterheadsResolutionsAndDisagreements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_resolutions_closed",
            table: "resolutions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_resolutions_state",
            table: "resolutions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links");

        migrationBuilder.DropCheckConstraint(
            name: "ck_destroyed_document_links_kind",
            table: "destroyed_document_links");

        migrationBuilder.DropCheckConstraint(
            name: "ck_contract_term_changes_field",
            table: "contract_term_changes");

        migrationBuilder.AddColumn<bool>(
            name: "requires_signature",
            table: "resolutions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "signed_wording",
            table: "resolutions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "wording",
            table: "resolutions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "letterhead_id",
            table: "document_types",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "letterhead_requisites",
            table: "document_types",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "requires_signed_resolutions",
            table: "document_types",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "disagreement_note",
            table: "contract_terms",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "case_evidence",
            columns: table => new
            {
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                record = table.Column<byte[]>(type: "bytea", nullable: true),
                inventory = table.Column<byte[]>(type: "bytea", nullable: true),
                digest = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                file_count = table.Column<int>(type: "integer", nullable: false),
                first_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                authority = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                authority_valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                renewal_count = table.Column<int>(type: "integer", nullable: false),
                renew_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failed_attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_case_evidence", x => x.case_file_id);
                table.CheckConstraint("ck_case_evidence_counts", "file_count >= 0 AND renewal_count >= 0 AND failed_attempts >= 0");
                table.CheckConstraint("ck_case_evidence_digest", "\"digest\" IN ('Sha256', 'Sha384', 'Sha512')");
                table.CheckConstraint("ck_case_evidence_failure", "num_nulls(failure, failed_at, next_attempt_at) IN (0, 3)");
                table.CheckConstraint("ck_case_evidence_record", "num_nulls(record, inventory, digest, first_stamped_at, last_stamped_at, authority, authority_valid_until, renew_at) IN (0, 8)");
                table.ForeignKey(
                    name: "fk_case_evidence_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "letterheads",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                layout = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                higher_body = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                full_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                short_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                uses_document_unit = table.Column<bool>(type: "boolean", nullable: false),
                unit = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                kind_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                phone = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                website = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_letterheads", x => x.id);
                table.CheckConstraint("ck_letterheads_kind", "\"kind\" IN ('General', 'Letter', 'Specific')");
                table.CheckConstraint("ck_letterheads_kind_name", "(kind = 'Specific') = (kind_name IS NOT NULL)");
                table.CheckConstraint("ck_letterheads_layout", "\"layout\" IN ('Centered', 'Cornered')");
                table.CheckConstraint("ck_letterheads_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_letterheads_name_length", "char_length(\"name\") <= 150");
            });

        migrationBuilder.CreateTable(
            name: "resolution_control_changes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_controlled = table.Column<bool>(type: "boolean", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_control_changes", x => x.id);
                table.CheckConstraint("ck_resolution_control_changes_reason", "is_controlled OR reason IS NOT NULL");
                table.ForeignKey(
                    name: "fk_resolution_control_changes_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_control_changes_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                wording = table.Column<int>(type: "integer", nullable: false),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_signatures", x => x.id);
                table.ForeignKey(
                    name: "fk_resolution_signatures_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "case_evidence_files",
            columns: table => new
            {
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "documents.id, no foreign key: the row goes with the case, not with the document"),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                digest = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_case_evidence_files", x => new { x.case_file_id, x.storage_key });
                table.CheckConstraint("ck_case_evidence_files_kind", "\"kind\" IN ('Document', 'Signature', 'Received')");
                table.ForeignKey(
                    name: "fk_case_evidence_files_case_evidence_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_evidence",
                    principalColumn: "case_file_id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_resolutions_closed",
            table: "resolutions",
            sql: "(state IN ('Active', 'Draft')) = (closed_at IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_resolutions_draft",
            table: "resolutions",
            sql: "state <> 'Draft' OR (requires_signature AND signed_wording IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_resolutions_signed_wording",
            table: "resolutions",
            sql: "signed_wording IS NULL OR signed_wording BETWEEN 0 AND wording");

        migrationBuilder.AddCheckConstraint(
            name: "ck_resolutions_state",
            table: "resolutions",
            sql: "\"state\" IN ('Active', 'Done', 'Cancelled', 'Draft')");

        migrationBuilder.CreateIndex(
            name: "ix_document_types_letterhead_id",
            table: "document_types",
            column: "letterhead_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_types_letterhead",
            table: "document_types",
            sql: "(letterhead_id IS NULL) = (letterhead_requisites IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links",
            sql: "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'DisagreementsTo', 'SettlementTo', 'Annuls')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_destroyed_document_links_kind",
            table: "destroyed_document_links",
            sql: "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'DisagreementsTo', 'SettlementTo', 'Annuls')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_contract_term_changes_field",
            table: "contract_term_changes",
            sql: "\"field\" IN ('Number', 'SignedOn', 'Subject', 'Amount', 'Currency', 'Vat', 'StartsOn', 'EndsOn', 'Prolongation', 'ProlongationMonths', 'NoticeDays', 'Responsible', 'Unit', 'Notes', 'DisagreementNote')");

        migrationBuilder.CreateIndex(
            name: "ix_case_evidence_renew_at",
            table: "case_evidence",
            column: "renew_at");

        migrationBuilder.CreateIndex(
            name: "ix_letterheads_name",
            table: "letterheads",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_control_changes_changed_at",
            table: "resolution_control_changes",
            column: "changed_at",
            filter: "NOT is_controlled");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_control_changes_resolution_id_changed_at",
            table: "resolution_control_changes",
            columns: new[] { "resolution_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_resolution_control_changes_user_id",
            table: "resolution_control_changes",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_signatures_resolution_id_wording",
            table: "resolution_signatures",
            columns: new[] { "resolution_id", "wording" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_document_types_letterhead_letterhead_id",
            table: "document_types",
            column: "letterhead_id",
            principalTable: "letterheads",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_document_types_letterhead_letterhead_id",
            table: "document_types");

        migrationBuilder.DropTable(
            name: "case_evidence_files");

        migrationBuilder.DropTable(
            name: "letterheads");

        migrationBuilder.DropTable(
            name: "resolution_control_changes");

        migrationBuilder.DropTable(
            name: "resolution_signatures");

        migrationBuilder.DropTable(
            name: "case_evidence");

        migrationBuilder.DropCheckConstraint(
            name: "ck_resolutions_closed",
            table: "resolutions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_resolutions_draft",
            table: "resolutions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_resolutions_signed_wording",
            table: "resolutions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_resolutions_state",
            table: "resolutions");

        migrationBuilder.DropIndex(
            name: "ix_document_types_letterhead_id",
            table: "document_types");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_types_letterhead",
            table: "document_types");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links");

        migrationBuilder.DropCheckConstraint(
            name: "ck_destroyed_document_links_kind",
            table: "destroyed_document_links");

        migrationBuilder.DropCheckConstraint(
            name: "ck_contract_term_changes_field",
            table: "contract_term_changes");

        migrationBuilder.DropColumn(
            name: "requires_signature",
            table: "resolutions");

        migrationBuilder.DropColumn(
            name: "signed_wording",
            table: "resolutions");

        migrationBuilder.DropColumn(
            name: "wording",
            table: "resolutions");

        migrationBuilder.DropColumn(
            name: "letterhead_id",
            table: "document_types");

        migrationBuilder.DropColumn(
            name: "letterhead_requisites",
            table: "document_types");

        migrationBuilder.DropColumn(
            name: "requires_signed_resolutions",
            table: "document_types");

        migrationBuilder.DropColumn(
            name: "disagreement_note",
            table: "contract_terms");

        migrationBuilder.AddCheckConstraint(
            name: "ck_resolutions_closed",
            table: "resolutions",
            sql: "(state = 'Active') = (closed_at IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_resolutions_state",
            table: "resolutions",
            sql: "\"state\" IN ('Active', 'Done', 'Cancelled')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links",
            sql: "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'Annuls')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_destroyed_document_links_kind",
            table: "destroyed_document_links",
            sql: "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'Annuls')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_contract_term_changes_field",
            table: "contract_term_changes",
            sql: "\"field\" IN ('Number', 'SignedOn', 'Subject', 'Amount', 'Currency', 'Vat', 'StartsOn', 'EndsOn', 'Prolongation', 'ProlongationMonths', 'NoticeDays', 'Responsible', 'Unit', 'Notes')");
    }
}
