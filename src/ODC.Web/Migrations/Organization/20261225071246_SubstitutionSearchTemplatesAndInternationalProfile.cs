using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261225071246_SubstitutionSearchTemplatesAndInternationalProfile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers");

        migrationBuilder.AddColumn<bool>(
            name: "signature_international",
            table: "saved_routes",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "role_id",
            table: "saved_route_signers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "source_id",
            table: "saved_route_signers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "source_kind",
            table: "saved_route_signers",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Person");

        migrationBuilder.AddColumn<string>(
            name: "source_name",
            table: "saved_route_signers",
            type: "character varying(400)",
            maxLength: 400,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "awaits_file",
            table: "documents",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "body_html",
            table: "documents",
            type: "character varying(204800)",
            maxLength: 204800,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "composed_from",
            table: "documents",
            type: "character(64)",
            fixedLength: true,
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "signature_international",
            table: "documents",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "template_id",
            table: "documents",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "acted_by_id",
            table: "document_signers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "address_id",
            table: "document_signers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "acted_for_user_id",
            table: "document_signatures",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "signature_international",
            table: "document_sent_versions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "acted_by_id",
            table: "document_sent_version_signers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "address_name",
            table: "document_sent_version_signers",
            type: "character varying(400)",
            maxLength: 400,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "acted_for_user_id",
            table: "document_refusals",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "acted_for_user_id",
            table: "annulled_signatures",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "document_route_addresses",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                source_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The unit of the position or the group; no foreign key: the step keeps its name when either is gone."),
                role_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "A role of the master database (no foreign key across databases)."),
                name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                unfilled_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_route_addresses", x => x.id);
                table.CheckConstraint("ck_document_route_addresses_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_route_addresses_kind", "\"kind\" IN ('Person', 'Position', 'Group')");
                table.CheckConstraint("ck_document_route_addresses_role", "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform')");
                table.CheckConstraint("ck_document_route_addresses_source", "(kind = 'Position' AND role_id IS NOT NULL) OR (kind = 'Group' AND role_id IS NULL)");
                table.CheckConstraint("ck_document_route_addresses_stage", "stage >= 1");
                table.ForeignKey(
                    name: "fk_document_route_addresses_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_templates",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                placeholders = table.Column<string>(type: "jsonb", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                uploaded_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_templates", x => x.id);
                table.CheckConstraint("ck_document_templates_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_document_templates_name_length", "char_length(\"name\") <= 150");
                table.CheckConstraint("ck_document_templates_placeholders", "jsonb_typeof(placeholders) = 'array'");
                table.ForeignKey(
                    name: "fk_document_templates_document_types_document_type_id",
                    column: x => x.document_type_id,
                    principalTable: "document_types",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_templates_members_uploaded_by_id",
                    column: x => x.uploaded_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_texts",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                failure_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                text = table.Column<string>(type: "text", nullable: true),
                is_truncated = table.Column<bool>(type: "boolean", nullable: false),
                extracted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                extractor_version = table.Column<int>(type: "integer", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                content = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "to_tsvector('simple'::regconfig, translate(coalesce(text, ''), '._-–—/\\@:;,+*~&?!=%#<>|^$\"''’‘ʼ`«»“”„()[]{}', '                                          '))", stored: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_texts", x => new { x.document_id, x.file_sha256 });
                table.CheckConstraint("ck_document_texts_state", "\"state\" IN ('Indexed', 'NoText', 'Unsupported', 'Failed')");
                table.ForeignKey(
                    name: "fk_document_texts_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "member_absences",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                substitute_id = table.Column<Guid>(type: "uuid", nullable: false),
                starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                announced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_member_absences", x => x.id);
                table.CheckConstraint("ck_member_absences_days", "ends_on >= starts_on");
                table.CheckConstraint("ck_member_absences_substitute", "substitute_id <> member_id");
                table.ForeignKey(
                    name: "fk_member_absences_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_member_absences_members_substitute_id",
                    column: x => x.substitute_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "signer_groups",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signer_groups", x => x.id);
                table.CheckConstraint("ck_signer_groups_name_length", "char_length(\"name\") <= 100");
            });

        migrationBuilder.CreateTable(
            name: "signer_group_members",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                group_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signer_group_members", x => x.id);
                table.ForeignKey(
                    name: "fk_signer_group_members_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_signer_group_members_signer_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "signer_groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_saved_route_signers_source_id",
            table: "saved_route_signers",
            column: "source_id",
            filter: "source_id IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_route_signers_source",
            table: "saved_route_signers",
            sql: "(source_kind = 'Person' AND source_id IS NULL AND role_id IS NULL) OR (source_kind = 'Position' AND source_id IS NOT NULL AND role_id IS NOT NULL) OR (source_kind = 'Group' AND source_id IS NOT NULL AND role_id IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_route_signers_source_kind",
            table: "saved_route_signers",
            sql: "\"source_kind\" IN ('Person', 'Position', 'Group')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled')");

        migrationBuilder.CreateIndex(
            name: "ix_documents_template_id",
            table: "documents",
            column: "template_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_source",
            table: "documents",
            sql: "(template_id IS NULL OR body_html IS NULL) AND (NOT awaits_file OR template_id IS NOT NULL OR body_html IS NOT NULL)");

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_acted_by_id",
            table: "document_signers",
            column: "acted_by_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_acted_for_user_id",
            table: "document_signatures",
            column: "acted_for_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_signers_acted_by_id",
            table: "document_sent_version_signers",
            column: "acted_by_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_acted_for_user_id",
            table: "document_refusals",
            column: "acted_for_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_acted_for_user_id",
            table: "annulled_signatures",
            column: "acted_for_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_route_addresses_document_id_order",
            table: "document_route_addresses",
            columns: new[] { "document_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_route_addresses_source_id_unresolved",
            table: "document_route_addresses",
            column: "source_id",
            filter: "resolved_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_templates_document_type_id",
            table: "document_templates",
            column: "document_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_templates_name",
            table: "document_templates",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_templates_uploaded_by_id",
            table: "document_templates",
            column: "uploaded_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_texts_content",
            table: "document_texts",
            column: "content")
            .Annotation("Npgsql:IndexMethod", "gin");

        migrationBuilder.CreateIndex(
            name: "ix_member_absences_member_id_ends_on_open",
            table: "member_absences",
            columns: new[] { "member_id", "ends_on" },
            filter: "ended_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_member_absences_starts_on_unsettled",
            table: "member_absences",
            column: "starts_on",
            filter: "settled_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_member_absences_substitute_id_ends_on_open",
            table: "member_absences",
            columns: new[] { "substitute_id", "ends_on" },
            filter: "ended_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_signer_group_members_group_id_user_id",
            table: "signer_group_members",
            columns: new[] { "group_id", "user_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_signer_group_members_user_id",
            table: "signer_group_members",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_signer_groups_name",
            table: "signer_groups",
            column: "name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_annulled_signatures_members_acted_for_user_id",
            table: "annulled_signatures",
            column: "acted_for_user_id",
            principalTable: "members",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_document_refusals_members_acted_for_user_id",
            table: "document_refusals",
            column: "acted_for_user_id",
            principalTable: "members",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_document_sent_version_signers_members_acted_by_id",
            table: "document_sent_version_signers",
            column: "acted_by_id",
            principalTable: "members",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_document_signatures_members_acted_for_user_id",
            table: "document_signatures",
            column: "acted_for_user_id",
            principalTable: "members",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_document_signers_members_acted_by_id",
            table: "document_signers",
            column: "acted_by_id",
            principalTable: "members",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_documents_document_template_template_id",
            table: "documents",
            column: "template_id",
            principalTable: "document_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The way back knows neither a step another member of a group took, nor an address that is no person, nor the
        // notifications of the new kinds: they go, so the former checks hold. A step still addressed to a position or
        // a group is lost with its table, and a document written in the cabinet keeps only its file.
        migrationBuilder.Sql("DELETE FROM notifications WHERE kind IN ('DocumentTaskDone', 'DocumentStepUnfilled');");
        migrationBuilder.Sql("DELETE FROM document_signers WHERE status = 'Superseded';");
        migrationBuilder.Sql("DELETE FROM document_sent_version_signers WHERE status = 'Superseded';");
        migrationBuilder.Sql("DELETE FROM saved_route_signers WHERE source_kind <> 'Person';");

        migrationBuilder.DropForeignKey(
            name: "fk_annulled_signatures_members_acted_for_user_id",
            table: "annulled_signatures");

        migrationBuilder.DropForeignKey(
            name: "fk_document_refusals_members_acted_for_user_id",
            table: "document_refusals");

        migrationBuilder.DropForeignKey(
            name: "fk_document_sent_version_signers_members_acted_by_id",
            table: "document_sent_version_signers");

        migrationBuilder.DropForeignKey(
            name: "fk_document_signatures_members_acted_for_user_id",
            table: "document_signatures");

        migrationBuilder.DropForeignKey(
            name: "fk_document_signers_members_acted_by_id",
            table: "document_signers");

        migrationBuilder.DropForeignKey(
            name: "fk_documents_document_template_template_id",
            table: "documents");

        migrationBuilder.DropTable(
            name: "document_route_addresses");

        migrationBuilder.DropTable(
            name: "document_templates");

        migrationBuilder.DropTable(
            name: "document_texts");

        migrationBuilder.DropTable(
            name: "member_absences");

        migrationBuilder.DropTable(
            name: "signer_group_members");

        migrationBuilder.DropTable(
            name: "signer_groups");

        migrationBuilder.DropIndex(
            name: "ix_saved_route_signers_source_id",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_route_signers_source",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_route_signers_source_kind",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_documents_template_id",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_source",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_document_signers_acted_by_id",
            table: "document_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers");

        migrationBuilder.DropIndex(
            name: "ix_document_signatures_acted_for_user_id",
            table: "document_signatures");

        migrationBuilder.DropIndex(
            name: "ix_document_sent_version_signers_acted_by_id",
            table: "document_sent_version_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers");

        migrationBuilder.DropIndex(
            name: "ix_document_refusals_acted_for_user_id",
            table: "document_refusals");

        migrationBuilder.DropIndex(
            name: "ix_annulled_signatures_acted_for_user_id",
            table: "annulled_signatures");

        migrationBuilder.DropColumn(
            name: "signature_international",
            table: "saved_routes");

        migrationBuilder.DropColumn(
            name: "role_id",
            table: "saved_route_signers");

        migrationBuilder.DropColumn(
            name: "source_id",
            table: "saved_route_signers");

        migrationBuilder.DropColumn(
            name: "source_kind",
            table: "saved_route_signers");

        migrationBuilder.DropColumn(
            name: "source_name",
            table: "saved_route_signers");

        migrationBuilder.DropColumn(
            name: "awaits_file",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "body_html",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "composed_from",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "signature_international",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "template_id",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "acted_by_id",
            table: "document_signers");

        migrationBuilder.DropColumn(
            name: "address_id",
            table: "document_signers");

        migrationBuilder.DropColumn(
            name: "acted_for_user_id",
            table: "document_signatures");

        migrationBuilder.DropColumn(
            name: "signature_international",
            table: "document_sent_versions");

        migrationBuilder.DropColumn(
            name: "acted_by_id",
            table: "document_sent_version_signers");

        migrationBuilder.DropColumn(
            name: "address_name",
            table: "document_sent_version_signers");

        migrationBuilder.DropColumn(
            name: "acted_for_user_id",
            table: "document_refusals");

        migrationBuilder.DropColumn(
            name: "acted_for_user_id",
            table: "annulled_signatures");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_status",
            table: "document_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_status",
            table: "document_sent_version_signers",
            sql: "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed')");
    }
}
