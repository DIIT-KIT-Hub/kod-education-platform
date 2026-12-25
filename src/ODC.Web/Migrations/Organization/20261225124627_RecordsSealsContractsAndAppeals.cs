using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261225124627_RecordsSealsContractsAndAppeals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_route_signers_role",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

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
            name: "ck_document_sent_version_signers_role",
            table: "document_sent_version_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_route_addresses_role",
            table: "document_route_addresses");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links");

        migrationBuilder.AddColumn<string>(
            name: "conditional_stages",
            table: "saved_routes",
            type: "jsonb",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<Guid>(
            name: "for_type_id",
            table: "saved_routes",
            type: "uuid",
            nullable: true,
            comment: "The type of documents the route is written for; no foreign key: document_types.default_route_id points here already.");

        migrationBuilder.AddColumn<string>(
            name: "edrpou",
            table: "organization_units",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "registration_number",
            table: "documents",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(32)",
            oldMaxLength: 32);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "annulled_at",
            table: "documents",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "annulment_act_id",
            table: "documents",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "annulment_grounds",
            table: "documents",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "annuls_document_id",
            table: "documents",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "case_file_id",
            table: "documents",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "conditional_stages",
            table: "documents",
            type: "jsonb",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "filed_at",
            table: "documents",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "filed_by_id",
            table: "documents",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "flow",
            table: "documents",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Internal");

        migrationBuilder.AddColumn<string>(
            name: "origin",
            table: "documents",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Created");

        migrationBuilder.AddColumn<DateOnly>(
            name: "registered_on",
            table: "documents",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_contract",
            table: "document_types",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "journal_id",
            table: "document_types",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "numbered_at",
            table: "document_types",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "OnCreation");

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "document_signatures",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<string>(
            name: "invited_name",
            table: "document_signatures",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "invited_signer_id",
            table: "document_signatures",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "document_signatures",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Signature");

        migrationBuilder.AddColumn<string>(
            name: "organization_code",
            table: "document_signatures",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "organization_name",
            table: "document_signatures",
            type: "character varying(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "conditional_stages",
            table: "document_sent_versions",
            type: "jsonb",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "document_refusals",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<string>(
            name: "invited_name",
            table: "document_refusals",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "invited_signer_id",
            table: "document_refusals",
            type: "uuid",
            nullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "annulled_signatures",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<string>(
            name: "invited_name",
            table: "annulled_signatures",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "invited_signer_id",
            table: "annulled_signatures",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "annulled_signatures",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Signature");

        migrationBuilder.AddColumn<string>(
            name: "organization_code",
            table: "annulled_signatures",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "organization_name",
            table: "annulled_signatures",
            type: "character varying(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "acquaintance_rounds",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                started_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                requires_signature = table.Column<bool>(type: "boolean", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                batches = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_rounds", x => x.id);
                table.CheckConstraint("ck_acquaintance_rounds_closed", "(state = 'Closed') = (closed_at IS NOT NULL) AND (closed_at IS NULL) = (closed_by_id IS NULL)");
                table.CheckConstraint("ck_acquaintance_rounds_state", "\"state\" IN ('Open', 'Closed')");
                table.ForeignKey(
                    name: "fk_acquaintance_rounds_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_rounds_members_closed_by_id",
                    column: x => x.closed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_rounds_members_started_by_id",
                    column: x => x.started_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appeal_topics",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_topics", x => x.id);
                table.CheckConstraint("ck_appeal_topics_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_appeal_topics_name_length", "char_length(\"name\") <= 150");
            });

        migrationBuilder.CreateTable(
            name: "contract_term_changes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                field = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                before = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                after = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                basis_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_contract_term_changes", x => x.id);
                table.CheckConstraint("ck_contract_term_changes_field", "\"field\" IN ('Number', 'SignedOn', 'Subject', 'Amount', 'Currency', 'Vat', 'StartsOn', 'EndsOn', 'Prolongation', 'ProlongationMonths', 'NoticeDays', 'Responsible', 'Unit', 'Notes')");
                table.ForeignKey(
                    name: "fk_contract_term_changes_document_basis_id",
                    column: x => x.basis_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_contract_term_changes_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_contract_term_changes_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "contract_terms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                signed_on = table.Column<DateOnly>(type: "date", nullable: true),
                subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                includes_vat = table.Column<bool>(type: "boolean", nullable: false),
                starts_on = table.Column<DateOnly>(type: "date", nullable: true),
                ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                prolongation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                prolongation_months = table.Column<int>(type: "integer", nullable: true),
                notice_days = table.Column<int>(type: "integer", nullable: true),
                notice_on = table.Column<DateOnly>(type: "date", nullable: true),
                responsible_id = table.Column<Guid>(type: "uuid", nullable: true),
                unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                closure = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                close_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_contract_terms", x => x.id);
                table.CheckConstraint("ck_contract_terms_amount", "amount >= 0 AND (amount IS NULL) = (currency IS NULL)");
                table.CheckConstraint("ck_contract_terms_closed", "(closure IS NULL) = (closed_on IS NULL) AND (closure IS NULL) = (closed_at IS NULL)");
                table.CheckConstraint("ck_contract_terms_closure", "\"closure\" IN ('Terminated', 'Completed')");
                table.CheckConstraint("ck_contract_terms_currency_code", "currency ~ '^[A-Z]{3}$'");
                table.CheckConstraint("ck_contract_terms_days", "ends_on >= starts_on");
                table.CheckConstraint("ck_contract_terms_prolongation", "\"prolongation\" IN ('None', 'Automatic')");
                table.CheckConstraint("ck_contract_terms_prolonged", "prolongation <> 'Automatic' OR (ends_on IS NOT NULL AND prolongation_months >= 1 AND notice_days >= 1 AND notice_on IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_contract_terms_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_contract_terms_members_closed_by_id",
                    column: x => x.closed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_contract_terms_members_responsible_id",
                    column: x => x.responsible_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_contract_terms_organization_units_unit_id",
                    column: x => x.unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "destruction_acts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                prepared_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                prepared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expert_id = table.Column<Guid>(type: "uuid", nullable: true),
                expert_approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                head_id = table.Column<Guid>(type: "uuid", nullable: true),
                head_approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                refusal_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                executed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                execution_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                executed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destruction_acts", x => x.id);
                table.CheckConstraint("ck_destruction_acts_approved", "state NOT IN ('Approved', 'Executing', 'Executed') OR (expert_id IS NOT NULL AND head_id IS NOT NULL AND approved_at IS NOT NULL)");
                table.CheckConstraint("ck_destruction_acts_number", "number >= 1");
                table.CheckConstraint("ck_destruction_acts_people", "expert_id <> prepared_by_id AND head_id <> prepared_by_id AND expert_id <> head_id");
                table.CheckConstraint("ck_destruction_acts_state", "\"state\" IN ('Pending', 'Approved', 'Refused', 'Cancelled', 'Executing', 'Executed')");
                table.ForeignKey(
                    name: "fk_destruction_acts_members_ended_by_id",
                    column: x => x.ended_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_executed_by_id",
                    column: x => x.executed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_expert_id",
                    column: x => x.expert_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_head_id",
                    column: x => x.head_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_prepared_by_id",
                    column: x => x.prepared_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_imports",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                container_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                imported_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                imported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                document_date = table.Column<DateOnly>(type: "date", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_imports", x => x.id);
                table.CheckConstraint("ck_document_imports_format", "\"format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.ForeignKey(
                    name: "fk_document_imports_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_imports_members_imported_by_id",
                    column: x => x.imported_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_integrity_checks",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                acknowledged_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                verifiable_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_integrity_checks", x => x.document_id);
                table.CheckConstraint("ck_document_integrity_checks_failure", "\"failure\" IN ('FileMissing', 'FileChanged', 'SignatureMissing', 'SignatureChanged')");
                table.CheckConstraint("ck_document_integrity_checks_failure_pair", "(failure IS NULL) = (failed_at IS NULL)");
                table.ForeignKey(
                    name: "fk_document_integrity_checks_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_integrity_checks_members_acknowledged_by_id",
                    column: x => x.acknowledged_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_invited_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                tax_number = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                edrpou = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                waiting_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_invited_signers", x => x.id);
                table.CheckConstraint("ck_document_invited_signers_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_invited_signers_edrpou", "edrpou ~ '^[0-9]{8}$'");
                table.CheckConstraint("ck_document_invited_signers_identity", "tax_number IS NOT NULL OR edrpou IS NOT NULL");
                table.CheckConstraint("ck_document_invited_signers_stage", "stage >= 1");
                table.CheckConstraint("ck_document_invited_signers_status", "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");
                table.CheckConstraint("ck_document_invited_signers_tax_number", "tax_number ~ '^[0-9]{10}$'");
                table.ForeignKey(
                    name: "fk_document_invited_signers_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_sent_version_invited",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sent_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A step of the document's route (no foreign key: the author may take the person off it meanwhile)."),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_version_invited", x => x.id);
                table.CheckConstraint("ck_document_sent_version_invited_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_sent_version_invited_stage", "stage >= 1");
                table.CheckConstraint("ck_document_sent_version_invited_status", "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");
                table.ForeignKey(
                    name: "fk_document_sent_version_invited_document_sent_versions_sent_v",
                    column: x => x.sent_version_id,
                    principalTable: "document_sent_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "external_invitations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A step of the document's route (no foreign key: the invitation outlives the step)."),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                invited_by_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The document's author (no foreign key: the document has one)."),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                pending_code = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                letter_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                letter_day = table.Column<DateOnly>(type: "date", nullable: false),
                letters_of_day = table.Column<int>(type: "integer", nullable: false),
                failed_proofs = table.Column<int>(type: "integer", nullable: false),
                identified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                certificate_issuer = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_invitations", x => x.id);
                table.CheckConstraint("ck_external_invitations_ended_at", "(state IN ('Pending', 'Identified')) = (ended_at IS NULL)");
                table.CheckConstraint("ck_external_invitations_failed_proofs", "failed_proofs >= 0");
                table.CheckConstraint("ck_external_invitations_letters_of_day", "letters_of_day >= 1");
                table.CheckConstraint("ck_external_invitations_state", "\"state\" IN ('Pending', 'Identified', 'Signed', 'Refused', 'Revoked', 'Expired')");
                table.ForeignKey(
                    name: "fk_external_invitations_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "external_proofs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                invitation_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "An invitation (no foreign key: the evidence outlives it)."),
                document_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A document (no foreign key: the evidence outlives it)."),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                statement_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                proven_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_proofs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "installed_document_packs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                pack_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                pack_version = table.Column<int>(type: "integer", nullable: false),
                types = table.Column<string>(type: "jsonb", nullable: false),
                route_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "saved_routes.id, not a foreign key: the route may be deleted later"),
                installed_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                installed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_installed_document_packs", x => x.id);
                table.CheckConstraint("ck_installed_document_packs_types", "jsonb_typeof(types) = 'array'");
                table.CheckConstraint("ck_installed_document_packs_version", "pack_version > 0");
                table.ForeignKey(
                    name: "fk_installed_document_packs_members_installed_by_id",
                    column: x => x.installed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "non_working_days",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_non_working_days", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "registration_journals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "citext", maxLength: 16, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                flow = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                index_template = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                is_built_in = table.Column<bool>(type: "boolean", nullable: false),
                is_for_appeals = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_registration_journals", x => x.id);
                table.CheckConstraint("ck_registration_journals_code", "code ~ '^[A-Za-z0-9_-]+$'");
                table.CheckConstraint("ck_registration_journals_code_length", "char_length(\"code\") <= 16");
                table.CheckConstraint("ck_registration_journals_flow", "\"flow\" IN ('Internal', 'Incoming', 'Outgoing')");
                table.CheckConstraint("ck_registration_journals_index_template", "position('{n}' in index_template) > 0");
                table.CheckConstraint("ck_registration_journals_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_registration_journals_name_length", "char_length(\"name\") <= 150");
            });

        migrationBuilder.CreateTable(
            name: "resolutions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                depth = table.Column<int>(type: "integer", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                due_on = table.Column<DateOnly>(type: "date", nullable: true),
                is_controlled = table.Column<bool>(type: "boolean", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                executed_on = table.Column<DateOnly>(type: "date", nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                cancel_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                revision = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolutions", x => x.id);
                table.CheckConstraint("ck_resolutions_closed", "(state = 'Active') = (closed_at IS NULL)");
                table.CheckConstraint("ck_resolutions_depth", "depth BETWEEN 1 AND 5 AND (depth = 1) = (parent_id IS NULL)");
                table.CheckConstraint("ck_resolutions_state", "\"state\" IN ('Active', 'Done', 'Cancelled')");
                table.ForeignKey(
                    name: "fk_resolutions_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_resolutions_members_author_id",
                    column: x => x.author_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolutions_resolutions_parent_id",
                    column: x => x.parent_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_entries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                round_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                unit_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                position = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                batch = table.Column<int>(type: "integer", nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_entries", x => x.id);
                table.CheckConstraint("ck_acquaintance_entries_acknowledged", "(state = 'Acknowledged') = (acknowledged_at IS NOT NULL) AND (acknowledged_at IS NULL) = (file_sha256 IS NULL)");
                table.CheckConstraint("ck_acquaintance_entries_state", "\"state\" IN ('Pending', 'Acknowledged')");
                table.ForeignKey(
                    name: "fk_acquaintance_entries_acquaintance_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "acquaintance_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_entries_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_entries_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                round_id = table.Column<Guid>(type: "uuid", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_notices", x => x.id);
                table.CheckConstraint("ck_acquaintance_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue', 'Requested')");
                table.ForeignKey(
                    name: "fk_acquaintance_notices_acquaintance_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "acquaintance_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_sources",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                round_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                target_id = table.Column<Guid>(type: "uuid", nullable: false),
                role_id = table.Column<Guid>(type: "uuid", nullable: true),
                with_sub_units = table.Column<bool>(type: "boolean", nullable: false),
                name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_sources", x => x.id);
                table.CheckConstraint("ck_acquaintance_sources_kind", "\"kind\" IN ('Unit', 'Position', 'Group', 'Person')");
                table.CheckConstraint("ck_acquaintance_sources_role", "(kind = 'Position') = (role_id IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_acquaintance_sources_acquaintance_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "acquaintance_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "contract_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                days = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_contract_notices", x => x.id);
                table.CheckConstraint("ck_contract_notices_kind", "\"kind\" IN ('Expiring', 'NoticeDeadline', 'Expired')");
                table.ForeignKey(
                    name: "fk_contract_notices_contract_terms_contract_id",
                    column: x => x.contract_id,
                    principalTable: "contract_terms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "case_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                index = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                retention_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                retention_years = table.Column<int>(type: "integer", nullable: true),
                schedule_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                document_count = table.Column<int>(type: "integer", nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                retain_until = table.Column<DateOnly>(type: "date", nullable: true),
                transferred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                transferred_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                destruction_act_id = table.Column<Guid>(type: "uuid", nullable: true),
                destroyed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                held_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_case_files", x => x.id);
                table.CheckConstraint("ck_case_files_act", "state NOT IN ('Destroying', 'Destroyed') OR destruction_act_id IS NOT NULL");
                table.CheckConstraint("ck_case_files_closed", "(state = 'Open') = (closed_at IS NULL)");
                table.CheckConstraint("ck_case_files_document_count", "document_count >= 0");
                table.CheckConstraint("ck_case_files_index_length", "char_length(\"index\") <= 32");
                table.CheckConstraint("ck_case_files_permanent", "retention_kind <> 'Permanent' OR (retain_until IS NULL AND destruction_act_id IS NULL AND state NOT IN ('Destroying', 'Destroyed'))");
                table.CheckConstraint("ck_case_files_retention", "(retention_kind = 'Years') = (retention_years IS NOT NULL) AND retention_years BETWEEN 1 AND 75");
                table.CheckConstraint("ck_case_files_retention_kind", "\"retention_kind\" IN ('Years', 'Permanent', 'UntilNoLongerNeeded')");
                table.CheckConstraint("ck_case_files_state", "\"state\" IN ('Open', 'Closed', 'Transferred', 'Destroying', 'Destroyed')");
                table.CheckConstraint("ck_case_files_year", "year BETWEEN 1990 AND 2100");
                table.ForeignKey(
                    name: "fk_case_files_destruction_act_destruction_act_id",
                    column: x => x.destruction_act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_case_files_members_closed_by_id",
                    column: x => x.closed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_case_files_members_transferred_by_id",
                    column: x => x.transferred_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_case_files_organization_units_organization_unit_id",
                    column: x => x.organization_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destroyed_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                act_id = table.Column<Guid>(type: "uuid", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destroyed_files", x => x.id);
                table.ForeignKey(
                    name: "fk_destroyed_files_destruction_acts_act_id",
                    column: x => x.act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_imported_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                import_id = table.Column<Guid>(type: "uuid", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                is_seal = table.Column<bool>(type: "boolean", nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                time_source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                verdict = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                cert_issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_serial = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                cert_subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_tax_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                cert_valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_imported_signatures", x => x.id);
                table.CheckConstraint("ck_document_imported_signatures_order", "\"order\" BETWEEN 1 AND 100");
                table.CheckConstraint("ck_document_imported_signatures_reason", "\"reason\" IN ('None', 'NotInForce', 'UnknownIssuer', 'Revoked', 'StatusUnknown', 'NotConfirmed', 'NotQualified', 'NotForSigning', 'ChangedLater', 'DoesNotMatch')");
                table.CheckConstraint("ck_document_imported_signatures_tax_id", "cert_tax_id LIKE '******%' AND length(cert_tax_id) <= 10");
                table.CheckConstraint("ck_document_imported_signatures_time_source", "\"time_source\" IN ('None', 'TimeStamp', 'SignatureAttribute')");
                table.CheckConstraint("ck_document_imported_signatures_verdict", "\"verdict\" IN ('Valid', 'ValidNoTimeProof', 'Indeterminate', 'Invalid')");
                table.ForeignKey(
                    name: "fk_document_imported_signatures_document_imports_import_id",
                    column: x => x.import_id,
                    principalTable: "document_imports",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "appeals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_collective = table.Column<bool>(type: "boolean", nullable: false),
                is_repeated = table.Column<bool>(type: "boolean", nullable: false),
                is_anonymous = table.Column<bool>(type: "boolean", nullable: false),
                is_simple = table.Column<bool>(type: "boolean", nullable: false),
                is_urgent = table.Column<bool>(type: "boolean", nullable: false),
                is_controlled = table.Column<bool>(type: "boolean", nullable: false),
                applicant_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                applicant_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                applicant_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                applicant_phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                applicant_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                social_category = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                way = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                forwarded_by = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                forwarded_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                received_on = table.Column<DateOnly>(type: "date", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                registration_index = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                registered_on = table.Column<DateOnly>(type: "date", nullable: false),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                registered_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                summary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                topic_id = table.Column<Guid>(type: "uuid", nullable: true),
                registration_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                responsible_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                executor_id = table.Column<Guid>(type: "uuid", nullable: true),
                assigned_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                informed_on = table.Column<DateOnly>(type: "date", nullable: true),
                redirected_to = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                redirected_on = table.Column<DateOnly>(type: "date", nullable: true),
                answer_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                answered_on = table.Column<DateOnly>(type: "date", nullable: true),
                fulfilled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                erased_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                revision = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeals", x => x.id);
                table.CheckConstraint("ck_appeals_applicant", "is_anonymous OR erased_at IS NOT NULL OR applicant_name IS NOT NULL");
                table.CheckConstraint("ck_appeals_closed", "(state IN ('Redirected', 'NotConsidered', 'Closed')) = (closed_at IS NOT NULL)");
                table.CheckConstraint("ck_appeals_erased", "erased_at IS NULL OR (closed_at IS NOT NULL AND applicant_name IS NULL AND applicant_key IS NULL AND applicant_address IS NULL AND applicant_phone IS NULL AND applicant_email IS NULL AND social_category IS NULL AND summary IS NULL)");
                table.CheckConstraint("ck_appeals_kind", "\"kind\" IN ('Proposal', 'Statement', 'Complaint', 'InformationRequest')");
                table.CheckConstraint("ck_appeals_outcome", "\"outcome\" IN ('Satisfied', 'Explained', 'Refused', 'Redirected', 'Other')");
                table.CheckConstraint("ck_appeals_state", "\"state\" IN ('Registered', 'InWork', 'Extended', 'Redirected', 'Answered', 'NotConsidered', 'Closed')");
                table.CheckConstraint("ck_appeals_way", "\"way\" IN ('InPerson', 'Post', 'Email', 'Phone', 'Electronic', 'Forwarded')");
                table.ForeignKey(
                    name: "fk_appeals_appeal_topic_topic_id",
                    column: x => x.topic_id,
                    principalTable: "appeal_topics",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_document_answer_document_id",
                    column: x => x.answer_document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_appeals_members_assigned_by_id",
                    column: x => x.assigned_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_members_executor_id",
                    column: x => x.executor_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_members_registered_by_id",
                    column: x => x.registered_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_organization_units_registration_unit_id",
                    column: x => x.registration_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_organization_units_responsible_unit_id",
                    column: x => x.responsible_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_registration_journal_journal_id",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_registrations",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "documents.id; no foreign key: the line of the journal outlives a document destroyed by an act (destroyed_documents.id then)."),
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                flow = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<long>(type: "bigint", nullable: false),
                registration_index = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                registered_on = table.Column<DateOnly>(type: "date", nullable: false),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                registered_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                correspondent_id = table.Column<Guid>(type: "uuid", nullable: true),
                correspondent_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                correspondent_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                correspondent_number = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                correspondent_date = table.Column<DateOnly>(type: "date", nullable: true),
                way = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                sheet_count = table.Column<int>(type: "integer", nullable: true),
                annex_count = table.Column<int>(type: "integer", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_registrations", x => x.document_id);
                table.CheckConstraint("ck_document_registrations_correspondent", "flow <> 'Incoming' OR (correspondent_name IS NOT NULL AND correspondent_key IS NOT NULL)");
                table.CheckConstraint("ck_document_registrations_correspondent_number_length", "char_length(\"correspondent_number\") <= 100");
                table.CheckConstraint("ck_document_registrations_counts", "sheet_count >= 0 AND annex_count >= 0");
                table.CheckConstraint("ck_document_registrations_flow", "\"flow\" IN ('Internal', 'Incoming', 'Outgoing')");
                table.CheckConstraint("ck_document_registrations_number", "number >= 1");
                table.CheckConstraint("ck_document_registrations_way", "\"way\" IN ('Email', 'Post', 'Courier', 'InPerson', 'ElectronicSystem', 'Other')");
                table.ForeignKey(
                    name: "fk_document_registrations_counterparties_correspondent_id",
                    column: x => x.correspondent_id,
                    principalTable: "counterparties",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_registrations_members_registered_by_id",
                    column: x => x.registered_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_registrations_registration_journals_journal_id",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "registration_journal_counters",
            columns: table => new
            {
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                last_number = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_registration_journal_counters", x => new { x.journal_id, x.year });
                table.CheckConstraint("ck_registration_journal_counters_last_number", "last_number >= 0");
                table.ForeignKey(
                    name: "fk_registration_journal_counters_registration_journals_journal",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "registration_journal_units",
            columns: table => new
            {
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                unit_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_registration_journal_units", x => new { x.journal_id, x.unit_id });
                table.ForeignKey(
                    name: "fk_registration_journal_units_organization_units_unit_id",
                    column: x => x.unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_registration_journal_units_registration_journals_journal_id",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_assignees",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                part = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                due_on = table.Column<DateOnly>(type: "date", nullable: true),
                assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                report_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reported_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                return_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_assignees", x => x.id);
                table.CheckConstraint("ck_resolution_assignees_part", "\"part\" IN ('Responsible', 'CoExecutor', 'ForInformation')");
                table.CheckConstraint("ck_resolution_assignees_state", "\"state\" IN ('Pending', 'Reported', 'Accepted', 'Returned')");
                table.ForeignKey(
                    name: "fk_resolution_assignees_members_decided_by_id",
                    column: x => x.decided_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_assignees_members_reported_by_id",
                    column: x => x.reported_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_assignees_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_assignees_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_due_changes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                previous_due_on = table.Column<DateOnly>(type: "date", nullable: true),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_due_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_resolution_due_changes_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_due_changes_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_signatures", x => x.id);
                table.ForeignKey(
                    name: "fk_acquaintance_signatures_acquaintance_entries_entry_id",
                    column: x => x.entry_id,
                    principalTable: "acquaintance_entries",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destroyed_documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                registration_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                type_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                is_built_in_type = table.Column<bool>(type: "boolean", nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "organization_units.id, no foreign key: the record outlives the unit"),
                package_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "the main document or its record, no foreign key"),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                signature_count = table.Column<int>(type: "integer", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                act_id = table.Column<Guid>(type: "uuid", nullable: false),
                destroyed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destroyed_documents", x => x.id);
                table.ForeignKey(
                    name: "fk_destroyed_documents_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destroyed_documents_destruction_acts_act_id",
                    column: x => x.act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destruction_act_cases",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                act_id = table.Column<Guid>(type: "uuid", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                index = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                retention_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                retention_years = table.Column<int>(type: "integer", nullable: true),
                schedule_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                retain_until = table.Column<DateOnly>(type: "date", nullable: false),
                document_count = table.Column<int>(type: "integer", nullable: false),
                destroyed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destruction_act_cases", x => x.id);
                table.CheckConstraint("ck_destruction_act_cases_retention_kind", "\"retention_kind\" IN ('Years', 'Permanent', 'UntilNoLongerNeeded')");
                table.ForeignKey(
                    name: "fk_destruction_act_cases_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_act_cases_destruction_acts_act_id",
                    column: x => x.act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "legal_holds",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_id = table.Column<Guid>(type: "uuid", nullable: true),
                reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                placed_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                placed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lifted_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                lifted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_legal_holds", x => x.id);
                table.CheckConstraint("ck_legal_holds_lifted", "(lifted_at IS NULL) = (lifted_by_id IS NULL)");
                table.CheckConstraint("ck_legal_holds_target", "(case_file_id IS NULL) <> (document_id IS NULL)");
                table.ForeignKey(
                    name: "fk_legal_holds_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_legal_holds_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_legal_holds_members_placed_by_id",
                    column: x => x.placed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appeal_actions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                appeal_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                day = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_actions", x => x.id);
                table.CheckConstraint("ck_appeal_actions_kind", "\"kind\" IN ('Registered', 'Assigned', 'Extended', 'Redirected', 'AnswerLinked', 'AnswerUnlinked', 'Answered', 'Closed', 'Reopened', 'FileLinked', 'FileUnlinked', 'Erased')");
                table.ForeignKey(
                    name: "fk_appeal_actions_appeals_appeal_id",
                    column: x => x.appeal_id,
                    principalTable: "appeals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appeal_actions_members_actor_id",
                    column: x => x.actor_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appeal_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                appeal_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                linked_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_files", x => x.id);
                table.ForeignKey(
                    name: "fk_appeal_files_appeals_appeal_id",
                    column: x => x.appeal_id,
                    principalTable: "appeals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appeal_files_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appeal_files_members_linked_by_id",
                    column: x => x.linked_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appeal_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                appeal_id = table.Column<Guid>(type: "uuid", nullable: false),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_notices", x => x.id);
                table.CheckConstraint("ck_appeal_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue')");
                table.ForeignKey(
                    name: "fk_appeal_notices_appeals_appeal_id",
                    column: x => x.appeal_id,
                    principalTable: "appeals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_answers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                assignee_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_answers", x => x.id);
                table.ForeignKey(
                    name: "fk_resolution_answers_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_resolution_answers_resolution_assignees_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "resolution_assignees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                assignee_id = table.Column<Guid>(type: "uuid", nullable: false),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_notices", x => x.id);
                table.CheckConstraint("ck_resolution_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue')");
                table.ForeignKey(
                    name: "fk_resolution_notices_resolution_assignees_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "resolution_assignees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "destroyed_document_links",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                destroyed_document_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_incoming = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destroyed_document_links", x => x.id);
                table.CheckConstraint("ck_destroyed_document_links_kind", "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'Annuls')");
                table.ForeignKey(
                    name: "fk_destroyed_document_links_destroyed_documents_destroyed_docu",
                    column: x => x.destroyed_document_id,
                    principalTable: "destroyed_documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_destroyed_document_links_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        // The built-in types were written once and are the organization's to change since: nothing of them is written
        // again but the new mark of the one that is a contract.
        migrationBuilder.UpdateData(
            table: "document_types",
            keyColumn: "id",
            keyValue: new Guid("d0c70000-0000-7000-8000-000000000007"),
            column: "is_contract",
            value: true);

        migrationBuilder.InsertData(
            table: "registration_journals",
            columns: new[] { "id", "code", "flow", "index_template", "is_active", "is_built_in", "name", "sort_order" },
            values: new object[,]
            {
                { new Guid("d0c70001-0000-7000-8000-000000000001"), "IN", "Incoming", "ВХ-{yyyy}/{n}", true, true, "Вхідні документи", 10 },
                { new Guid("d0c70001-0000-7000-8000-000000000002"), "OUT", "Outgoing", "ВИХ-{yyyy}/{n}", true, true, "Вихідні документи", 20 },
                { new Guid("d0c70001-0000-7000-8000-000000000003"), "INT", "Internal", "ВН-{yyyy}/{n}", true, true, "Внутрішні документи", 30 }
            });

        migrationBuilder.InsertData(
            table: "registration_journals",
            columns: new[] { "id", "code", "flow", "index_template", "is_active", "is_built_in", "is_for_appeals", "name", "sort_order" },
            values: new object[,]
            {
                { new Guid("d0c70001-0000-7000-8000-000000000004"), "AP-PRO", "Incoming", "ПР-{yyyy}/{n}", true, true, true, "Пропозиції громадян", 110 },
                { new Guid("d0c70001-0000-7000-8000-000000000005"), "AP-STM", "Incoming", "ЗА-{yyyy}/{n}", true, true, true, "Заяви громадян", 120 },
                { new Guid("d0c70001-0000-7000-8000-000000000006"), "AP-CMP", "Incoming", "СК-{yyyy}/{n}", true, true, true, "Скарги громадян", 130 },
                { new Guid("d0c70001-0000-7000-8000-000000000007"), "AP-INF", "Incoming", "ЗІ-{yyyy}/{n}", true, true, true, "Запити на публічну інформацію", 140 }
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_routes_conditional_stages",
            table: "saved_routes",
            sql: "jsonb_typeof(conditional_stages) = 'array'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_route_signers_role",
            table: "saved_route_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_organization_units_edrpou",
            table: "organization_units",
            sql: "edrpou ~ '^[0-9]{8}$'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'DocumentAnnulled')");

        migrationBuilder.CreateIndex(
            name: "ix_documents_annulment_act_id",
            table: "documents",
            column: "annulment_act_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_documents_annuls_document_id",
            table: "documents",
            column: "annuls_document_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_case_file_id_filed_at",
            table: "documents",
            columns: new[] { "case_file_id", "filed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_filed_by_id",
            table: "documents",
            column: "filed_by_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_annulled",
            table: "documents",
            sql: "(status = 'Annulled' OR (status = 'Archived' AND archived_from IS NOT DISTINCT FROM 'Annulled')) = (annulled_at IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_annulment_act",
            table: "documents",
            sql: "(annuls_document_id IS NULL OR annulment_grounds IS NOT NULL) AND (annulment_grounds IS NULL OR (annulment_act_id IS NULL AND annulled_at IS NULL AND package_id IS NULL AND annex_count = 0))");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_archived_from",
            table: "documents",
            sql: "\"archived_from\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived', 'Approved', 'Annulled')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_case_file",
            table: "documents",
            sql: "(case_file_id IS NULL) = (filed_at IS NULL) AND (case_file_id IS NULL) = (filed_by_id IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_conditional_stages",
            table: "documents",
            sql: "jsonb_typeof(conditional_stages) = 'array'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_flow",
            table: "documents",
            sql: "\"flow\" IN ('Internal', 'Incoming', 'Outgoing')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_imported",
            table: "documents",
            sql: "origin <> 'Imported' OR (status IN ('Signed', 'Archived') AND submitted_at IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_origin",
            table: "documents",
            sql: "\"origin\" IN ('Created', 'Imported')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_registered_on",
            table: "documents",
            sql: "registered_on IS NULL OR registration_number IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_status",
            table: "documents",
            sql: "\"status\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived', 'Approved', 'Annulled')");

        migrationBuilder.CreateIndex(
            name: "ix_document_types_journal_id",
            table: "document_types",
            column: "journal_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_types_numbered_at",
            table: "document_types",
            sql: "\"numbered_at\" IN ('OnCreation', 'OnRegistration')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_role",
            table: "document_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_seal_uses",
            table: "document_signatures",
            column: "signed_at",
            filter: "kind = 'Seal'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signatures_kind",
            table: "document_signatures",
            sql: "\"kind\" IN ('Signature', 'Seal')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signatures_seal",
            table: "document_signatures",
            sql: "(kind = 'Seal' AND organization_code ~ '^[0-9]{8}$' AND organization_name IS NOT NULL) OR (kind = 'Signature' AND organization_code IS NULL AND organization_name IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signatures_signer",
            table: "document_signatures",
            sql: "(user_id IS NULL) <> (invited_signer_id IS NULL) AND (invited_signer_id IS NULL) = (invited_name IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_versions_conditional_stages",
            table: "document_sent_versions",
            sql: "jsonb_typeof(conditional_stages) = 'array'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_role",
            table: "document_sent_version_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_route_addresses_role",
            table: "document_route_addresses",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_refusals_signer",
            table: "document_refusals",
            sql: "(user_id IS NULL) <> (invited_signer_id IS NULL) AND (invited_signer_id IS NULL) = (invited_name IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links",
            sql: "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'Annuls')");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_seal_uses",
            table: "annulled_signatures",
            column: "signed_at",
            filter: "kind = 'Seal'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_annulled_signatures_kind",
            table: "annulled_signatures",
            sql: "\"kind\" IN ('Signature', 'Seal')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_annulled_signatures_seal",
            table: "annulled_signatures",
            sql: "(kind = 'Seal' AND organization_code ~ '^[0-9]{8}$' AND organization_name IS NOT NULL) OR (kind = 'Signature' AND organization_code IS NULL AND organization_name IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_annulled_signatures_signer",
            table: "annulled_signatures",
            sql: "(user_id IS NULL) <> (invited_signer_id IS NULL) AND (invited_signer_id IS NULL) = (invited_name IS NULL)");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_document_id",
            table: "acquaintance_entries",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_member_id_document_id",
            table: "acquaintance_entries",
            columns: new[] { "member_id", "document_id" });

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_round_id_member_id",
            table: "acquaintance_entries",
            columns: new[] { "round_id", "member_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_round_id_state_member_id",
            table: "acquaintance_entries",
            columns: new[] { "round_id", "state", "member_id" });

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_notices_round_id_day",
            table: "acquaintance_notices",
            columns: new[] { "round_id", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_closed_by_id",
            table: "acquaintance_rounds",
            column: "closed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_document_id_started_at",
            table: "acquaintance_rounds",
            columns: new[] { "document_id", "started_at" });

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_due_at",
            table: "acquaintance_rounds",
            column: "due_at",
            filter: "state = 'Open' AND completed_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_started_by_id",
            table: "acquaintance_rounds",
            column: "started_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_signatures_entry_id",
            table: "acquaintance_signatures",
            column: "entry_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_sources_round_id",
            table: "acquaintance_sources",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_actions_actor_id",
            table: "appeal_actions",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_actions_appeal_id_at",
            table: "appeal_actions",
            columns: new[] { "appeal_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_appeal_files_appeal_id_document_id",
            table: "appeal_files",
            columns: new[] { "appeal_id", "document_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeal_files_document_id",
            table: "appeal_files",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_files_linked_by_id",
            table: "appeal_files",
            column: "linked_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_notices_appeal_id_due_on_day",
            table: "appeal_notices",
            columns: new[] { "appeal_id", "due_on", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeal_topics_name",
            table: "appeal_topics",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeals_answer_document_id",
            table: "appeals",
            column: "answer_document_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_applicant_key_registered_on",
            table: "appeals",
            columns: new[] { "applicant_key", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_applicant_name_trgm",
            table: "appeals",
            column: "applicant_name")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_assigned_by_id",
            table: "appeals",
            column: "assigned_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_closed_at",
            table: "appeals",
            column: "closed_at",
            filter: "erased_at IS NULL AND closed_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_executor_id_state",
            table: "appeals",
            columns: new[] { "executor_id", "state" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_journal_id",
            table: "appeals",
            column: "journal_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registered_by_id",
            table: "appeals",
            column: "registered_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registered_on",
            table: "appeals",
            column: "registered_on");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registration_index",
            table: "appeals",
            column: "registration_index",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registration_index_trgm",
            table: "appeals",
            column: "registration_index")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registration_unit_id_registered_on",
            table: "appeals",
            columns: new[] { "registration_unit_id", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_responsible_unit_id_registered_on",
            table: "appeals",
            columns: new[] { "responsible_unit_id", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_state_due_at",
            table: "appeals",
            columns: new[] { "state", "due_at" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_subject_trgm",
            table: "appeals",
            column: "subject")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_topic_id",
            table: "appeals",
            column: "topic_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_closed_by_id",
            table: "case_files",
            column: "closed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_destruction_act_id",
            table: "case_files",
            column: "destruction_act_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_organization_unit_id",
            table: "case_files",
            column: "organization_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_state_retain_until",
            table: "case_files",
            columns: new[] { "state", "retain_until" });

        migrationBuilder.CreateIndex(
            name: "ix_case_files_transferred_by_id",
            table: "case_files",
            column: "transferred_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_year_index",
            table: "case_files",
            columns: new[] { "year", "index" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_contract_notices_contract_id_kind_day_days",
            table: "contract_notices",
            columns: new[] { "contract_id", "kind", "day", "days" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_contract_term_changes_basis_id",
            table: "contract_term_changes",
            column: "basis_id",
            filter: "basis_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_contract_term_changes_document_id_changed_at",
            table: "contract_term_changes",
            columns: new[] { "document_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_contract_term_changes_user_id",
            table: "contract_term_changes",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_closed_by_id",
            table: "contract_terms",
            column: "closed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_document_id",
            table: "contract_terms",
            column: "document_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_ends_on_open",
            table: "contract_terms",
            column: "ends_on",
            filter: "closure IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_notice_on_open",
            table: "contract_terms",
            column: "notice_on",
            filter: "closure IS NULL AND notice_on IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_responsible_id",
            table: "contract_terms",
            column: "responsible_id");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_unit_id",
            table: "contract_terms",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_document_links_destroyed_document_id",
            table: "destroyed_document_links",
            column: "destroyed_document_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_document_links_document_id",
            table: "destroyed_document_links",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_documents_act_id",
            table: "destroyed_documents",
            column: "act_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_documents_case_file_id",
            table: "destroyed_documents",
            column: "case_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_documents_registration_number",
            table: "destroyed_documents",
            column: "registration_number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_files_act_id_case_file_id",
            table: "destroyed_files",
            columns: new[] { "act_id", "case_file_id" });

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_files_storage_key",
            table: "destroyed_files",
            column: "storage_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_destruction_act_cases_act_id_case_file_id",
            table: "destruction_act_cases",
            columns: new[] { "act_id", "case_file_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_destruction_act_cases_case_file_id",
            table: "destruction_act_cases",
            column: "case_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_ended_by_id",
            table: "destruction_acts",
            column: "ended_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_executed_by_id",
            table: "destruction_acts",
            column: "executed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_expert_id",
            table: "destruction_acts",
            column: "expert_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_head_id",
            table: "destruction_acts",
            column: "head_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_prepared_by_id",
            table: "destruction_acts",
            column: "prepared_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_state",
            table: "destruction_acts",
            column: "state");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_year_number",
            table: "destruction_acts",
            columns: new[] { "year", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imported_signatures_import_id_order",
            table: "document_imported_signatures",
            columns: new[] { "import_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imports_container_sha256",
            table: "document_imports",
            column: "container_sha256",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imports_document_id",
            table: "document_imports",
            column: "document_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imports_imported_by_id",
            table: "document_imports",
            column: "imported_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_acknowledged_by_id",
            table: "document_integrity_checks",
            column: "acknowledged_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_checked_at",
            table: "document_integrity_checks",
            column: "checked_at");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_failed_at",
            table: "document_integrity_checks",
            column: "failed_at",
            filter: "failure IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_verifiable_until",
            table: "document_integrity_checks",
            column: "verifiable_until");

        migrationBuilder.CreateIndex(
            name: "ix_document_invited_signers_document_id_order",
            table: "document_invited_signers",
            columns: new[] { "document_id", "order" });

        migrationBuilder.CreateIndex(
            name: "ix_document_invited_signers_due_at_pending",
            table: "document_invited_signers",
            column: "due_at",
            filter: "status = 'Pending' AND due_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_correspondent_document",
            table: "document_registrations",
            columns: new[] { "correspondent_id", "correspondent_number", "correspondent_date" },
            unique: true,
            filter: "flow = 'Incoming' AND correspondent_id IS NOT NULL AND correspondent_number IS NOT NULL AND correspondent_date IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_journal_id_registered_on",
            table: "document_registrations",
            columns: new[] { "journal_id", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_named_document",
            table: "document_registrations",
            columns: new[] { "correspondent_key", "correspondent_number", "correspondent_date" },
            unique: true,
            filter: "flow = 'Incoming' AND correspondent_id IS NULL AND correspondent_number IS NOT NULL AND correspondent_date IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_number",
            table: "document_registrations",
            columns: new[] { "journal_id", "year", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_registered_by_id",
            table: "document_registrations",
            column: "registered_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_invited_sent_version_id_order",
            table: "document_sent_version_invited",
            columns: new[] { "sent_version_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_code_hash",
            table: "external_invitations",
            column: "code_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_document_id",
            table: "external_invitations",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_expires_at_live",
            table: "external_invitations",
            column: "expires_at",
            filter: "state IN ('Pending', 'Identified')");

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_invited_signer_id_sent_at",
            table: "external_invitations",
            columns: new[] { "invited_signer_id", "sent_at" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_letter_day",
            table: "external_invitations",
            column: "letter_day");

        migrationBuilder.CreateIndex(
            name: "ix_external_proofs_invitation_id",
            table: "external_proofs",
            column: "invitation_id");

        migrationBuilder.CreateIndex(
            name: "ix_external_proofs_statement_hash",
            table: "external_proofs",
            column: "statement_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_installed_document_packs_installed_by_id",
            table: "installed_document_packs",
            column: "installed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_installed_document_packs_pack_id_installed_at",
            table: "installed_document_packs",
            columns: new[] { "pack_id", "installed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_legal_holds_case_file_id",
            table: "legal_holds",
            column: "case_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_legal_holds_document_id",
            table: "legal_holds",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_legal_holds_placed_by_id",
            table: "legal_holds",
            column: "placed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_non_working_days_day",
            table: "non_working_days",
            column: "day",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_registration_journal_units_unit_id",
            table: "registration_journal_units",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_registration_journals_code",
            table: "registration_journals",
            columns: new[] { "code", "is_for_appeals" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_registration_journals_name",
            table: "registration_journals",
            columns: new[] { "name", "is_for_appeals" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_answers_assignee_id_document_id",
            table: "resolution_answers",
            columns: new[] { "assignee_id", "document_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_answers_document_id",
            table: "resolution_answers",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_decided_by_id",
            table: "resolution_assignees",
            column: "decided_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_reported_by_id",
            table: "resolution_assignees",
            column: "reported_by_id",
            filter: "reported_by_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_resolution_id_user_id",
            table: "resolution_assignees",
            columns: new[] { "resolution_id", "user_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_user_id_state_due_on",
            table: "resolution_assignees",
            columns: new[] { "user_id", "state", "due_on" });

        migrationBuilder.CreateIndex(
            name: "ix_resolution_due_changes_resolution_id_changed_at",
            table: "resolution_due_changes",
            columns: new[] { "resolution_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_resolution_due_changes_user_id",
            table: "resolution_due_changes",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_notices_assignee_id_due_on_day",
            table: "resolution_notices",
            columns: new[] { "assignee_id", "due_on", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_author_id_state_due_on",
            table: "resolutions",
            columns: new[] { "author_id", "state", "due_on" });

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_document_id",
            table: "resolutions",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_parent_id",
            table: "resolutions",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_state_due_on",
            table: "resolutions",
            columns: new[] { "state", "due_on" });

        migrationBuilder.AddForeignKey(
            name: "fk_document_types_registration_journal_journal_id",
            table: "document_types",
            column: "journal_id",
            principalTable: "registration_journals",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_documents_case_files_case_file_id",
            table: "documents",
            column: "case_file_id",
            principalTable: "case_files",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_documents_documents_annulment_act_id",
            table: "documents",
            column: "annulment_act_id",
            principalTable: "documents",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_documents_documents_annuls_document_id",
            table: "documents",
            column: "annuls_document_id",
            principalTable: "documents",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_documents_members_filed_by_id",
            table: "documents",
            column: "filed_by_id",
            principalTable: "members",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The way back destroys no evidence: the former version has no place for a signature or a refusal of an invited
        // person, nor for a seal of the organization (it would read as the keeper's own signature), so it stops while the
        // database holds one. Everything else this version added goes with its tables and columns.
        migrationBuilder.Sql(
            """
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM document_signatures WHERE user_id IS NULL OR kind = 'Seal')
                   OR EXISTS (SELECT 1 FROM annulled_signatures WHERE user_id IS NULL OR kind = 'Seal')
                   OR EXISTS (SELECT 1 FROM document_refusals WHERE user_id IS NULL) THEN
                    RAISE EXCEPTION 'The database holds signatures or refusals of invited people, or seals of the organization. The version before has no place for them, so this migration is not taken back.';
                END IF;
            END $$;
            """);

        migrationBuilder.DropForeignKey(
            name: "fk_document_types_registration_journal_journal_id",
            table: "document_types");

        migrationBuilder.DropForeignKey(
            name: "fk_documents_case_files_case_file_id",
            table: "documents");

        migrationBuilder.DropForeignKey(
            name: "fk_documents_documents_annulment_act_id",
            table: "documents");

        migrationBuilder.DropForeignKey(
            name: "fk_documents_documents_annuls_document_id",
            table: "documents");

        migrationBuilder.DropForeignKey(
            name: "fk_documents_members_filed_by_id",
            table: "documents");

        migrationBuilder.DropTable(
            name: "acquaintance_notices");

        migrationBuilder.DropTable(
            name: "acquaintance_signatures");

        migrationBuilder.DropTable(
            name: "acquaintance_sources");

        migrationBuilder.DropTable(
            name: "appeal_actions");

        migrationBuilder.DropTable(
            name: "appeal_files");

        migrationBuilder.DropTable(
            name: "appeal_notices");

        migrationBuilder.DropTable(
            name: "contract_notices");

        migrationBuilder.DropTable(
            name: "contract_term_changes");

        migrationBuilder.DropTable(
            name: "destroyed_document_links");

        migrationBuilder.DropTable(
            name: "destroyed_files");

        migrationBuilder.DropTable(
            name: "destruction_act_cases");

        migrationBuilder.DropTable(
            name: "document_imported_signatures");

        migrationBuilder.DropTable(
            name: "document_integrity_checks");

        migrationBuilder.DropTable(
            name: "document_invited_signers");

        migrationBuilder.DropTable(
            name: "document_registrations");

        migrationBuilder.DropTable(
            name: "document_sent_version_invited");

        migrationBuilder.DropTable(
            name: "external_invitations");

        migrationBuilder.DropTable(
            name: "external_proofs");

        migrationBuilder.DropTable(
            name: "installed_document_packs");

        migrationBuilder.DropTable(
            name: "legal_holds");

        migrationBuilder.DropTable(
            name: "non_working_days");

        migrationBuilder.DropTable(
            name: "registration_journal_counters");

        migrationBuilder.DropTable(
            name: "registration_journal_units");

        migrationBuilder.DropTable(
            name: "resolution_answers");

        migrationBuilder.DropTable(
            name: "resolution_due_changes");

        migrationBuilder.DropTable(
            name: "resolution_notices");

        migrationBuilder.DropTable(
            name: "acquaintance_entries");

        migrationBuilder.DropTable(
            name: "appeals");

        migrationBuilder.DropTable(
            name: "contract_terms");

        migrationBuilder.DropTable(
            name: "destroyed_documents");

        migrationBuilder.DropTable(
            name: "document_imports");

        migrationBuilder.DropTable(
            name: "resolution_assignees");

        migrationBuilder.DropTable(
            name: "acquaintance_rounds");

        migrationBuilder.DropTable(
            name: "appeal_topics");

        migrationBuilder.DropTable(
            name: "registration_journals");

        migrationBuilder.DropTable(
            name: "case_files");

        migrationBuilder.DropTable(
            name: "resolutions");

        migrationBuilder.DropTable(
            name: "destruction_acts");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_routes_conditional_stages",
            table: "saved_routes");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_route_signers_role",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_organization_units_edrpou",
            table: "organization_units");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_documents_annulment_act_id",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_documents_annuls_document_id",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_documents_case_file_id_filed_at",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_documents_filed_by_id",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_annulled",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_annulment_act",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_archived_from",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_case_file",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_conditional_stages",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_flow",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_imported",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_origin",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_registered_on",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_status",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_document_types_journal_id",
            table: "document_types");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_types_numbered_at",
            table: "document_types");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_role",
            table: "document_signers");

        migrationBuilder.DropIndex(
            name: "ix_document_signatures_seal_uses",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signatures_kind",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signatures_seal",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signatures_signer",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_versions_conditional_stages",
            table: "document_sent_versions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_role",
            table: "document_sent_version_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_route_addresses_role",
            table: "document_route_addresses");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_refusals_signer",
            table: "document_refusals");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links");

        migrationBuilder.DropIndex(
            name: "ix_annulled_signatures_seal_uses",
            table: "annulled_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_annulled_signatures_kind",
            table: "annulled_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_annulled_signatures_seal",
            table: "annulled_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_annulled_signatures_signer",
            table: "annulled_signatures");

        migrationBuilder.DropColumn(
            name: "conditional_stages",
            table: "saved_routes");

        migrationBuilder.DropColumn(
            name: "for_type_id",
            table: "saved_routes");

        migrationBuilder.DropColumn(
            name: "edrpou",
            table: "organization_units");

        migrationBuilder.DropColumn(
            name: "annulled_at",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "annulment_act_id",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "annulment_grounds",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "annuls_document_id",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "case_file_id",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "conditional_stages",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "filed_at",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "filed_by_id",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "flow",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "origin",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "registered_on",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "is_contract",
            table: "document_types");

        migrationBuilder.DropColumn(
            name: "journal_id",
            table: "document_types");

        migrationBuilder.DropColumn(
            name: "numbered_at",
            table: "document_types");

        migrationBuilder.DropColumn(
            name: "invited_name",
            table: "document_signatures");

        migrationBuilder.DropColumn(
            name: "invited_signer_id",
            table: "document_signatures");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "document_signatures");

        migrationBuilder.DropColumn(
            name: "organization_code",
            table: "document_signatures");

        migrationBuilder.DropColumn(
            name: "organization_name",
            table: "document_signatures");

        migrationBuilder.DropColumn(
            name: "conditional_stages",
            table: "document_sent_versions");

        migrationBuilder.DropColumn(
            name: "invited_name",
            table: "document_refusals");

        migrationBuilder.DropColumn(
            name: "invited_signer_id",
            table: "document_refusals");

        migrationBuilder.DropColumn(
            name: "invited_name",
            table: "annulled_signatures");

        migrationBuilder.DropColumn(
            name: "invited_signer_id",
            table: "annulled_signatures");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "annulled_signatures");

        migrationBuilder.DropColumn(
            name: "organization_code",
            table: "annulled_signatures");

        migrationBuilder.DropColumn(
            name: "organization_name",
            table: "annulled_signatures");

        // What the former checks do not know: the notifications of the new kinds and the steps of the seal go; an annulled
        // document is signed or approved again, as it was before its parties annulled it; a link of a new kind becomes
        // a plain relation unless the two documents have one; a document that waits for its registration gets a number
        // made of its identifier, since the former version has none without a number.
        migrationBuilder.Sql(
            """
            DELETE FROM notifications WHERE kind NOT IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled');
            DELETE FROM document_signers WHERE role = 'Seal';
            DELETE FROM document_sent_version_signers WHERE role = 'Seal';
            DELETE FROM document_route_addresses WHERE role = 'Seal';
            DELETE FROM saved_route_signers WHERE role = 'Seal';
            UPDATE documents SET status = CASE WHEN EXISTS (SELECT 1 FROM document_signatures s WHERE s.document_id = documents.id) THEN 'Signed' ELSE 'Approved' END WHERE status = 'Annulled';
            UPDATE documents SET archived_from = CASE WHEN EXISTS (SELECT 1 FROM document_signatures s WHERE s.document_id = documents.id) THEN 'Signed' ELSE 'Approved' END WHERE archived_from = 'Annulled';
            UPDATE document_links l SET kind = 'Related' WHERE l.kind IN ('SupplementTo', 'ActTo', 'Annuls') AND NOT EXISTS (SELECT 1 FROM document_links r WHERE r.from_id = l.from_id AND r.to_id = l.to_id AND r.kind = 'Related');
            DELETE FROM document_links WHERE kind IN ('SupplementTo', 'ActTo', 'Annuls');
            UPDATE documents SET registration_number = 'БН-' || left(replace(id::text, '-', ''), 28) WHERE registration_number IS NULL;
            """);

        migrationBuilder.AlterColumn<string>(
            name: "registration_number",
            table: "documents",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "character varying(32)",
            oldMaxLength: 32,
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "document_signatures",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "document_refusals",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "user_id",
            table: "annulled_signatures",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_route_signers_role",
            table: "saved_route_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled')");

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
            name: "ck_document_sent_version_signers_role",
            table: "document_sent_version_signers",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_route_addresses_role",
            table: "document_route_addresses",
            sql: "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_links_kind",
            table: "document_links",
            sql: "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo')");
    }
}
